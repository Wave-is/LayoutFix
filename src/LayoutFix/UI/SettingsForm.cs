using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using LayoutFix.Core.Interfaces;
using LayoutFix.Core.Models;
using LayoutFix.Core.Services;
using LayoutFix.Infrastructure.Services;
using LayoutFix.Services;
using LayoutFix.UI.Controls;

namespace LayoutFix.UI;

public class SettingsForm : Form
{
    public class LangItem { public string Code { get; set; } = ""; public string Name { get; set; } = ""; }

    private readonly ISettingsService _settingsService;
    private readonly ILocalizationService _locService;
    private readonly ILoggerService _logger;
    private readonly ModelDownloadService _modelDownloadService;
    private readonly ITranslationHistoryService _translationHistoryService;
    private readonly ITranslationCredentialStore _translationCredentials;
    private readonly IAppUpdateService? _updateService;
    private readonly IProfileSyncService _profileSyncService;
    private readonly IAutoStartService _autoStartService;
    private readonly LayoutFix.Services.SettingsPersistenceCoordinator _persistenceCoordinator;
    private readonly CancellationTokenSource _lifetimeCancellation = new();
    private AppSettings _currentSettings;

    // UI Panels
    private Panel _pnlTopBar = null!;
    private Panel _pnlSidebar = null!;
    private Panel _pnlContent = null!;
    private Button _activeTabButton = null!;
    private Button _btnGeneral = null!;

    // Tabs
    private Panel _tabGeneral = null!;
    private Panel _tabLanguages = null!;
    private Panel _tabHotkeys = null!;
    private Panel _tabExceptions = null!;
    private Panel _tabDict = null!;
    private Panel _tabTranslate = null!;
    private Panel _tabAbout = null!;

    // Form settings
    private Color _bgColor = Color.FromArgb(28, 28, 30);
    private Color _sidebarColor = Color.FromArgb(35, 35, 38);
    private Color _textColor = Color.White;
    private Color _accentColor = Color.FromArgb(0, 120, 215);

    public SettingsForm(
        ISettingsService settingsService,
        IAutoStartService autoStartService,
        ILocalizationService locService,
        ILoggerService logger,
        ModelDownloadService modelDownloadService,
        ITranslationHistoryService translationHistoryService,
        ITranslationCredentialStore translationCredentials,
        IAppUpdateService? updateService = null,
        IProfileSyncService? profileSyncService = null)
    {
        _settingsService = settingsService;
        _autoStartService = autoStartService;
        _locService = locService;
        _logger = logger;
        _modelDownloadService = modelDownloadService;
        _translationHistoryService = translationHistoryService;
        _translationCredentials = translationCredentials;
        _updateService = updateService;
        _profileSyncService = profileSyncService ?? new ProfileSyncService();
        _currentSettings = _settingsService.Current;
        _persistenceCoordinator = new LayoutFix.Services.SettingsPersistenceCoordinator(
            _settingsService,
            autoStartService,
            _currentSettings.AutoStart);

        InitializeComponent();
        this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ApplyTheme();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _btnGeneral?.PerformClick();
    }

    private void InitializeComponent()
    {
        // PerMonitorV2 scales the form for the active monitor. Content inside
        // every tab is laid out by containers rather than sibling coordinates,
        // so translated text and 125-200% Windows scaling cannot move one
        // control over another.
        this.AutoScaleMode = AutoScaleMode.Dpi;
        this.AutoScaleDimensions = new SizeF(96F, 96F);
        this.Text = _locService.GetString("Settings_Title", "LayoutFix");
        this.Size = new Size(1320, 760);
        this.MinimumSize = new Size(1000, 650);
        this.StartPosition = FormStartPosition.CenterScreen;
        this.Font = new Font("Segoe UI", 10F);
        this.FormBorderStyle = FormBorderStyle.None;
        this.BackColor = _bgColor;

        _pnlTopBar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Color.Transparent };
        _pnlTopBar.MouseDown += PnlTopBar_MouseDown;
        
        var lblTitle = new Label
        {
            Text = "LayoutFix",
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            Padding = new Padding(20, 0, 0, 0),
            TextAlign = ContentAlignment.MiddleLeft
        };
        lblTitle.MouseDown += PnlTopBar_MouseDown;

        var btnClose = new Button { Text = "✕", ForeColor = _textColor, FlatStyle = FlatStyle.Flat, Dock = DockStyle.Right, Width = 40, Cursor = Cursors.Hand };
        btnClose.FlatAppearance.BorderSize = 0;
        btnClose.Click += (s, e) => this.Close();

        _pnlTopBar.Controls.Add(btnClose);
        _pnlTopBar.Controls.Add(lblTitle);

        _pnlSidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 290,
            BackColor = _sidebarColor,
            Padding = new Padding(0, 20, 0, 0)
        };

        _pnlContent = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _bgColor,
            Padding = new Padding(30)
        };

        this.Controls.Add(_pnlContent);
        this.Controls.Add(_pnlSidebar);
        this.Controls.Add(_pnlTopBar);

        InitializeTabs();
        InitializeSidebar();

        this.FormClosing += (s, e) =>
        {
            _lifetimeCancellation.Cancel();
            if (_persistenceCoordinator.HasPendingChanges)
                SaveSettings(retryPendingOnly: true);
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var isDark = _currentSettings.AppTheme == "Dark" || (_currentSettings.AppTheme == "Auto" && IsSystemDarkTheme());
        ThemeManager.ApplyWindows11Chrome(this, isDark, enableMica: true);
    }

    private void SaveSettings(bool retryPendingOnly = false)
    {
        try
        {
            if (retryPendingOnly)
                _persistenceCoordinator.RetryPending(_currentSettings);
            else
                _persistenceCoordinator.Save(_currentSettings);
        }
        catch (LayoutFix.Services.SettingsPersistenceException ex)
        {
            _logger.LogError(ex.SafeLogMessage, ex);
            ShowSettingsSaveError();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                "DiagnosticCode: LF-ST-003 | Action: settings-save | Stage: unknown | Outcome: failed",
                ex);
            ShowSettingsSaveError();
        }
    }

    private void OfferRestart()
    {
        var result = MessageBox.Show(
            this,
            _locService.GetString(
                "Settings_RestartRequiredMessage",
                "Language changed. Restart LayoutFix now to apply all changes?"),
            _locService.GetString("Settings_RestartRequired", "Restart required"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information);

        if (result != DialogResult.Yes)
            return;

        try
        {
            var exePath = Application.ExecutablePath;
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                // A short delay lets this process release the single-instance
                // mutex before the relaunched one starts, or it would see the
                // mutex still held and immediately exit with nothing running.
                Arguments = $"/C timeout /t 1 /nobreak >nul & start \"\" \"{exePath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            Application.Exit();
        }
        catch (Exception ex)
        {
            _logger.LogError("Failed to restart LayoutFix after a language change", ex);
        }
    }

    private void ShowSettingsSaveError()
    {
        MessageBox.Show(
            _locService.GetString(
                "Settings_SaveErrorMessage",
                "Settings could not be saved. Check file and Windows startup permissions."),
            _locService.GetString("Settings_SaveErrorTitle", "Settings not saved"),
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    private void ApplyTheme()
    {
        bool isDark = _currentSettings.AppTheme == "Dark" || (_currentSettings.AppTheme == "Auto" && IsSystemDarkTheme());
        
        _bgColor = isDark ? Color.FromArgb(28, 28, 30) : Color.FromArgb(243, 243, 243);
        _sidebarColor = isDark ? Color.FromArgb(35, 35, 38) : Color.FromArgb(230, 230, 230);
        _textColor = isDark ? Color.White : Color.Black;

        this.BackColor = _bgColor;
        _pnlSidebar.BackColor = _sidebarColor;
        _pnlContent.BackColor = _bgColor;
        if (IsHandleCreated)
            ThemeManager.ApplyWindows11Chrome(this, isDark, enableMica: true);

        UpdateThemeRecursive(this);

        if (_activeTabButton != null)
        {
            _activeTabButton.BackColor = _accentColor;
            _activeTabButton.ForeColor = Color.White;
        }
    }

    private void UpdateThemeRecursive(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is CardPanel card)
            {
                card.CardBackColor = _bgColor == Color.FromArgb(28, 28, 30) ? Color.FromArgb(35, 35, 35) : Color.White;
                card.CardBorderColor = _bgColor == Color.FromArgb(28, 28, 30) ? Color.FromArgb(60, 60, 60) : Color.LightGray;
                card.Invalidate();
            }
            else if (c is ToggleSwitch ts)
            {
                if (c.Parent is CardPanel) ts.BackColor = (c.Parent as CardPanel)!.CardBackColor;
                else ts.BackColor = _bgColor;
                ts.Invalidate();
            }
            else if (c is Label lbl &&
                     lbl.ForeColor != _accentColor &&
                     lbl.ForeColor != Color.Gray &&
                     lbl.ForeColor != Color.Orange)
            {
                lbl.ForeColor = _textColor;
            }
            else if (c is Button btn)
            {
                if (btn is HotkeyBadgeButton badge)
                {
                    badge.IsDarkTheme = _bgColor == Color.FromArgb(28, 28, 30);
                    badge.BackColor = _sidebarColor;
                    badge.ForeColor = _textColor;
                    badge.Invalidate();
                }
                else if (btn.Parent == _pnlSidebar && btn != _activeTabButton)
                {
                    btn.ForeColor = _bgColor == Color.FromArgb(28, 28, 30) ? Color.DarkGray : Color.DimGray;
                }
                else if (btn.Parent == _pnlTopBar)
                {
                    btn.ForeColor = _textColor;
                }
            }
            else if (c is ComboBox cb)
            {
                cb.BackColor = _sidebarColor;
                cb.ForeColor = _textColor;
            }
            else if (c is ListBox lb)
            {
                lb.BackColor = _sidebarColor;
                lb.ForeColor = _textColor;
            }
            else if (c is TextBox tb && !tb.ReadOnly)
            {
                tb.BackColor = ReferenceEquals(tb, _txtSettingsSearch) ? _bgColor : _sidebarColor;
                tb.ForeColor = _textColor;
                tb.BorderStyle = BorderStyle.FixedSingle;
            }
            else if (c is TableLayoutPanel tlp)
            {
                tlp.ForeColor = _textColor;
                tlp.BackColor = HasAncestor<CardPanel>(tlp) ? Color.Transparent : _bgColor;
            }

            if (c.HasChildren) UpdateThemeRecursive(c);
        }
    }

    private static bool HasAncestor<T>(Control control) where T : Control
    {
        for (var parent = control.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is T)
                return true;
        }

        return false;
    }

    private bool IsSystemDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            if (val != null && val is int i) return i == 0;
        }
        catch { }
        return true;
    }

    private readonly List<(Button NavButton, Panel TabPanel)> _sidebarTabs = [];
    private TextBox? _txtSettingsSearch;

    private void InitializeSidebar()
    {
        _pnlSidebar.Padding = new Padding(0, 8, 0, 0);
        var searchPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 42,
            Padding = new Padding(14, 4, 14, 8),
            BackColor = Color.Transparent
        };
        _txtSettingsSearch = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = _locService.GetString("Settings_SearchPlaceholder", "Search settings..."),
            BackColor = _bgColor,
            ForeColor = _textColor,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9.5F),
            AccessibleName = "Settings.Search"
        };
        _txtSettingsSearch.TextChanged += (_, _) => ApplySettingsSearch(_txtSettingsSearch.Text);
        searchPanel.Controls.Add(_txtSettingsSearch);

        _btnGeneral = AddSidebarButton("⚙️ " + _locService.GetString("Settings_General", "Settings"), _tabGeneral);
        AddSidebarButton("🌐 " + _locService.GetString("Settings_Languages", "Languages"), _tabLanguages);
        AddSidebarButton("⌨️ " + _locService.GetString("Settings_Hotkeys", "Hotkeys"), _tabHotkeys);
        AddSidebarButton("🛡️ " + _locService.GetString("Settings_Exceptions", "Exceptions"), _tabExceptions);
        AddSidebarButton("📖 " + _locService.GetString("Settings_Dict", "Dictionary"), _tabDict);
        AddSidebarButton("🌍 " + _locService.GetString("Settings_Translate", "Auto-Translate"), _tabTranslate);
        AddSidebarButton("ℹ️ " + _locService.GetString("Settings_About", "About"), _tabAbout);

        _pnlSidebar.Controls.Add(searchPanel);
        searchPanel.SendToBack();
    }

    private void ApplySettingsSearch(string? query)
    {
        var term = query?.Trim() ?? string.Empty;
        var hasQuery = term.Length > 0;
        Panel? firstMatchedTab = null;

        foreach (var (navButton, tabPanel) in _sidebarTabs)
        {
            var tabMatched = !hasQuery || TabContainsText(tabPanel, term);
            if (hasQuery && tabMatched && firstMatchedTab == null)
                firstMatchedTab = tabPanel;

            if (navButton != _activeTabButton)
            {
                navButton.ForeColor = hasQuery && tabMatched
                    ? _accentColor
                    : (_bgColor == Color.FromArgb(28, 28, 30) ? Color.DarkGray : Color.DimGray);
            }
        }

        if (hasQuery && firstMatchedTab != null && !firstMatchedTab.Visible)
        {
            var targetButton = _sidebarTabs.FirstOrDefault(t => ReferenceEquals(t.TabPanel, firstMatchedTab)).NavButton;
            targetButton?.PerformClick();
        }
    }

    private static bool TabContainsText(Control root, string term)
    {
        foreach (Control child in root.Controls)
        {
            if (child is Label or Button or GroupBox or CheckBox &&
                !string.IsNullOrWhiteSpace(child.Text) &&
                child.Text.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (child.HasChildren && TabContainsText(child, term))
                return true;
        }
        return false;
    }

    private Button AddSidebarButton(string text, Panel targetPanel)
    {
        var btn = new Button
        {
            Text = "  " + text,
            Dock = DockStyle.Top,
            Height = 50,
            FlatStyle = FlatStyle.Flat,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 11F, FontStyle.Regular),
            ForeColor = Color.DarkGray,
            Cursor = Cursors.Hand,
            BackColor = Color.Transparent
        };
        btn.FlatAppearance.BorderSize = 0;

        btn.Click += (s, e) =>
        {
            foreach (Control c in _pnlContent.Controls) c.Visible = false;
            foreach (Control c in _pnlSidebar.Controls)
            {
                if (c is Button b && b.Parent == _pnlSidebar)
                {
                    b.ForeColor = _bgColor == Color.FromArgb(28, 28, 30) ? Color.DarkGray : Color.DimGray;
                    b.BackColor = Color.Transparent;
                    b.Font = new Font("Segoe UI", 11F, FontStyle.Regular);
                }
            }
            
            targetPanel.Visible = true;
            targetPanel.BringToFront();
            ResetScrollPositions(targetPanel);
            targetPanel.BeginInvoke(() => ResetScrollPositions(targetPanel));

            btn.ForeColor = Color.White;
            btn.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            btn.BackColor = _accentColor;
            _activeTabButton = btn;
            // Switching a large AutoScroll page can invalidate the sidebar
            // background without repainting every inactive native Button.
            // Repaint the complete navigation tree so no labels disappear
            // until the next mouse-over or window expose event.
            _pnlSidebar.Invalidate(invalidateChildren: true);
        };

        _pnlSidebar.Controls.Add(btn);
        _sidebarTabs.Add((btn, targetPanel));
        btn.BringToFront();
        return btn;
    }

    private static void ResetScrollPositions(Control root)
    {
        if (root is ScrollableControl scrollable && scrollable.AutoScroll)
            scrollable.AutoScrollPosition = Point.Empty;

        foreach (Control child in root.Controls)
            ResetScrollPositions(child);
    }

    private void InitializeTabs()
    {
        _tabGeneral = CreateTabPanel();
        _tabLanguages = CreateTabPanel();
        _tabHotkeys = CreateTabPanel();
        _tabExceptions = CreateTabPanel();
        _tabDict = CreateTabPanel();
        _tabTranslate = CreateTabPanel();
        _tabAbout = CreateTabPanel();

        BuildGeneralTab();
        BuildLanguagesTab();
        BuildHotkeysTab();
        BuildExceptionsTab();
        BuildDictionaryTab();
        BuildTranslateTab();
        BuildAboutTab();

        _pnlContent.Controls.AddRange(new[] { _tabGeneral, _tabLanguages, _tabHotkeys, _tabExceptions, _tabDict, _tabTranslate, _tabAbout });
    }

    private Panel CreateTabPanel()
    {
        return new Panel { Dock = DockStyle.Fill, Visible = false };
    }

    private void BuildGeneralTab()
    {
        var viewport = CreateSettingsViewport(out var stack);
        AddStackRow(stack, CreatePageTitle(_locService.GetString("Settings_General", "App Settings")), 12);

        AddStackRow(stack, CreateToggleSetting(
            _locService.GetString("Settings_AutoConv", "Enable automatic correction while typing"),
            _currentSettings.AutoConversionEnabled,
            v => { _currentSettings.AutoConversionEnabled = v; SaveSettings(); },
            "General.AutoCorrection"));
        AddStackRow(stack, CreateToggleSetting(
            _locService.GetString("Settings_SmartCapsLock", "Fix accidental Caps Lock (hELLO → Hello)"),
            _currentSettings.SmartCapsLockEnabled,
            v => { _currentSettings.SmartCapsLockEnabled = v; SaveSettings(); },
            "General.SmartCapsLock"));
        AddStackRow(stack, CreateToggleSetting(
            _locService.GetString("Settings_CaretIndicator", "Show floating language pill near cursor"),
            _currentSettings.CaretIndicatorEnabled,
            v => { _currentSettings.CaretIndicatorEnabled = v; SaveSettings(); },
            "General.CaretIndicator"));
        AddStackRow(stack, CreateToggleSetting(
            _locService.GetString("Settings_UndoHud", "Show quick Undo mini-bar after auto-correction"),
            _currentSettings.AutoCorrectionUndoHudEnabled,
            v => { _currentSettings.AutoCorrectionUndoHudEnabled = v; SaveSettings(); },
            "General.UndoHud"));
        AddStackRow(stack, CreateToggleSetting(
            _locService.GetString("Settings_AutoStart", "Start with Windows"),
            _currentSettings.AutoStart,
            v => { _currentSettings.AutoStart = v; SaveSettings(); },
            "General.AutoStart"));
        AddStackRow(stack, CreateToggleSetting(
            _locService.GetString(
                "Settings_AutoUpdate",
                "Automatically download stable updates"),
            _currentSettings.AutoUpdateEnabled,
            v =>
            {
                _currentSettings.AutoUpdateEnabled = v;
                SaveSettings();
                if (v)
                    _updateService?.StartAutomaticCheck();
            },
            "General.AutoUpdate"));
        AddStackRow(stack, CreateToggleSetting(
            _locService.GetString("Settings_Sound", "Enable sound notifications"),
            _currentSettings.SoundEnabled,
            v => { _currentSettings.SoundEnabled = v; SaveSettings(); },
            "General.Sound"));
        AddStackRow(stack, CreateToggleSetting(
            _locService.GetString("Settings_Notifications", "Show diagnostic popup messages (LF-... codes)"),
            _currentSettings.NotificationsEnabled,
            v => { _currentSettings.NotificationsEnabled = v; SaveSettings(); },
            "General.Notifications"));
        AddStackRow(stack, CreateToggleSetting(
            _locService.GetString("Settings_Flags", "Use country flags in tray"),
            _currentSettings.UseFlagIcons,
            v => { _currentSettings.UseFlagIcons = v; SaveSettings(); },
            "General.Flags"));
        AddStackRow(stack, CreateToggleSetting(
            _locService.GetString("Settings_Logging", "Diagnostic logs for testing (include application name)"),
            _currentSettings.LoggingEnabled,
            v => { _currentSettings.LoggingEnabled = v; SaveSettings(); },
            "General.Logging"));
        AddStackRow(stack, CreateLogDirectorySetting(), 8);

        var cmbTheme = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 170,
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            AccessibleName = "General.Theme"
        };
        cmbTheme.Items.AddRange(new[]
        {
            _locService.GetString("Settings_ThemeAuto", "Follow Windows"),
            _locService.GetString("Settings_ThemeLight", "Light"),
            _locService.GetString("Settings_ThemeDark", "Dark")
        });
        cmbTheme.SelectedIndex = _currentSettings.AppTheme switch { "Dark" => 2, "Light" => 1, _ => 0 };
        cmbTheme.SelectedIndexChanged += (s, e) =>
        {
            _currentSettings.AppTheme = cmbTheme.SelectedIndex switch { 2 => "Dark", 1 => "Light", _ => "Auto" };
            SaveSettings();
            ApplyTheme();
        };
        AddStackRow(stack, CreateControlSettingRow(
            _locService.GetString("Settings_Theme", "Color theme"),
            cmbTheme,
            "General.ThemeRow"));

        var cmbLang = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 170,
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            AccessibleName = "General.InterfaceLanguage"
        };

        var locales = new LangItem[] {
            new LangItem{ Code="en", Name="English" }, new LangItem{ Code="ru", Name="Русский" }, new LangItem{ Code="uk", Name="Українська" },
            new LangItem{ Code="de", Name="Deutsch" }, new LangItem{ Code="pl", Name="Polski" }, new LangItem{ Code="es", Name="Español" },
            new LangItem{ Code="cs", Name="Čeština" }, new LangItem{ Code="fr", Name="Français" }, new LangItem{ Code="it", Name="Italiano" },
            new LangItem{ Code="tr", Name="Türkçe" }, new LangItem{ Code="kk", Name="Қазақ тілі" }, new LangItem{ Code="ka", Name="ქართული" },
            new LangItem{ Code="sr", Name="Српски" }, new LangItem{ Code="hy", Name="Հայերեն" }, new LangItem{ Code="he", Name="עברית" },
            new LangItem{ Code="ro", Name="Română" }, new LangItem{ Code="sk", Name="Slovenčina" }, new LangItem{ Code="nl", Name="Nederlands" },
            new LangItem{ Code="bg", Name="Български" }, new LangItem{ Code="el", Name="Ελληνικά" }, new LangItem{ Code="th", Name="ไทย" },
            new LangItem{ Code="pt", Name="Português" }
        };
        cmbLang.DataSource = locales;
        cmbLang.DisplayMember = "Name";
        cmbLang.ValueMember = "Code";
        cmbLang.SelectedValue = _currentSettings.UiLanguage;
        
        cmbLang.SelectedIndexChanged += (s, e) =>
        {
            if (cmbLang.SelectedValue is string code && _currentSettings.UiLanguage != code)
            {
                _currentSettings.UiLanguage = code;
                _locService.SetCulture(code);
                SaveSettings();
                OfferRestart();
            }
        };

        AddStackRow(stack, CreateControlSettingRow(
            _locService.GetString("Settings_InterfaceLanguage", "Interface language"),
            cmbLang,
            "General.InterfaceLanguageRow"));

        var btnOnboarding = new Button
        {
            Text = _locService.GetString("Settings_OpenOnboarding", "Run setup wizard..."),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(150, 32),
            Height = 32,
            Padding = new Padding(12, 0, 12, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            Cursor = Cursors.Hand,
            AccessibleName = "General.OpenOnboarding"
        };
        btnOnboarding.FlatAppearance.BorderSize = 0;
        btnOnboarding.Click += (_, _) =>
        {
            using var wizard = new OnboardingForm(_settingsService, _autoStartService, _locService);
            wizard.ShowDialog(this);
        };
        AddStackRow(stack, CreateControlSettingRow(
            _locService.GetString("Settings_OnboardingLabel", "Interactive setup guide"),
            btnOnboarding,
            "General.OnboardingRow"));

        _tabGeneral.Controls.Add(viewport);
    }

    private const int SettingsControlColumnWidth = 190;

    private static void MeasureNow(Control control) => control.Size = control.GetPreferredSize(Size.Empty);

    private Panel CreateSettingsViewport(out TableLayoutPanel stack)
    {
        stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            GrowStyle = TableLayoutPanelGrowStyle.AddRows,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = _bgColor
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var viewport = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = _bgColor
        };
        viewport.Controls.Add(stack);
        return viewport;
    }

    private static void AddStackRow(TableLayoutPanel stack, Control control, int bottomMargin = 4)
    {
        var row = stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Dock = DockStyle.Top;
        control.Margin = new Padding(0, 0, 0, bottomMargin);
        stack.Controls.Add(control, 0, row);
    }

    private Label CreatePageTitle(string text) => new()
    {
        Text = text,
        ForeColor = _textColor,
        Font = new Font("Segoe UI", 18F, FontStyle.Bold),
        AutoSize = true
    };

    private TableLayoutPanel CreateControlSettingRow(string title, Control control, string accessibleName)
    {
        var row = new TableLayoutPanel
        {
            Height = 44,
            MinimumSize = new Size(0, 44),
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = _bgColor,
            AccessibleName = accessibleName
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SettingsControlColumnWidth));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var label = new Label
        {
            Text = title,
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 12F),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = false,
            Margin = Padding.Empty
        };
        control.Anchor = AnchorStyles.None;
        control.Margin = Padding.Empty;
        row.Controls.Add(label, 0, 0);
        row.Controls.Add(control, 1, 0);
        return row;
    }

    private TableLayoutPanel CreateToggleSetting(
        string title,
        bool initialValue,
        Action<bool> onChanged,
        string accessibleName)
    {
        var sw = new ToggleSwitch
        {
            Checked = initialValue,
            BackColor = _bgColor,
            AccessibleName = accessibleName + ".Toggle"
        };
        sw.CheckedChanged += (s, e) => onChanged(sw.Checked);
        return CreateControlSettingRow(title, sw, accessibleName);
    }

    private TableLayoutPanel CreateLogDirectorySetting()
    {
        var row = new TableLayoutPanel
        {
            Height = 78,
            MinimumSize = new Size(0, 78),
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = _bgColor,
            AccessibleName = "General.LogDirectory"
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        row.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        row.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

        var label = new Label
        {
            Text = _locService.GetString(
                "Settings_LogDirectory",
                "Log folder (local, mapped drive, or network share)"),
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 11F),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };

        var editor = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = _bgColor
        };
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var txtDirectory = new TextBox
        {
            Text = _currentSettings.DiagnosticLogDirectory,
            PlaceholderText = DiagnosticLogPath.DefaultDirectory,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 8, 4),
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            BorderStyle = BorderStyle.FixedSingle,
            AccessibleName = "General.LogDirectory.Path"
        };
        var btnBrowse = CreateLogDirectoryButton(
            _locService.GetString("Settings_Browse", "Browse..."),
            "General.LogDirectory.Browse");
        var btnSave = CreateLogDirectoryButton(
            _locService.GetString("Settings_Save", "Save"),
            "General.LogDirectory.Save");
        var btnDefault = CreateLogDirectoryButton(
            _locService.GetString("Settings_Default", "Default"),
            "General.LogDirectory.Default");

        void ApplyDirectory()
        {
            if (!DiagnosticLogPath.TryNormalizeDirectory(
                    txtDirectory.Text,
                    out var normalizedDirectory))
            {
                MessageBox.Show(
                    this,
                    _locService.GetString(
                        "Settings_LogDirectoryInvalidMessage",
                        "Enter an absolute local, mapped-drive, or UNC folder path."),
                    _locService.GetString(
                        "Settings_LogDirectoryInvalidTitle",
                        "Invalid log folder"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                txtDirectory.Focus();
                return;
            }

            txtDirectory.Text = normalizedDirectory;
            _currentSettings.DiagnosticLogDirectory = normalizedDirectory;
            SaveSettings();
        }

        btnBrowse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = _locService.GetString(
                    "Settings_LogDirectoryBrowseTitle",
                    "Select a folder for LayoutFix diagnostic logs"),
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            txtDirectory.Text = dialog.SelectedPath;
            ApplyDirectory();
        };
        btnSave.Click += (_, _) => ApplyDirectory();
        btnDefault.Click += (_, _) =>
        {
            txtDirectory.Clear();
            ApplyDirectory();
        };
        txtDirectory.KeyDown += (_, eventArgs) =>
        {
            if (eventArgs.KeyCode != Keys.Enter)
                return;
            eventArgs.SuppressKeyPress = true;
            ApplyDirectory();
        };

        editor.Controls.Add(txtDirectory, 0, 0);
        editor.Controls.Add(btnBrowse, 1, 0);
        editor.Controls.Add(btnSave, 2, 0);
        editor.Controls.Add(btnDefault, 3, 0);
        row.Controls.Add(label, 0, 0);
        row.Controls.Add(editor, 0, 1);
        return row;
    }

    private Button CreateLogDirectoryButton(string text, string accessibleName)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            Margin = new Padding(4),
            BackColor = _accentColor,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            AccessibleName = accessibleName,
            AutoEllipsis = true
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private void BuildLanguagesTab()
    {
        var viewport = CreateSettingsViewport(out var stack);
        AddStackRow(stack, CreatePageTitle(
            _locService.GetString("Settings_Languages", "Language & Keyboard Layouts")), 12);

        var activeKeyboardLayoutIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var preloadKey = Registry.CurrentUser.OpenSubKey(@"Keyboard Layout\Preload");
            if (preloadKey != null)
            {
                foreach (string valName in preloadKey.GetValueNames())
                {
                    string? hklStr = preloadKey.GetValue(valName)?.ToString();
                    if (!string.IsNullOrEmpty(hklStr))
                    {
                        // Match either the whole string or the lower 4 bytes to handle d0010419 etc
                        activeKeyboardLayoutIds.Add(hklStr.TrimStart('0').ToLower());
                        if (hklStr.Length >= 4)
                        {
                            activeKeyboardLayoutIds.Add(hklStr.Substring(hklStr.Length - 4).ToLower());
                        }
                    }
                }
            }
        }
        catch { }

        var useWindowsLayouts = CreateToggleSetting(
            _locService.GetString(
                "Settings_UseWindowsLayouts",
                "Use installed Windows keyboard layouts"),
            _currentSettings.UseWindowsLayoutList,
            value =>
            {
                _currentSettings.UseWindowsLayoutList = value;
                SaveSettings();
            },
            "Languages.UseWindowsLayouts");
        AddStackRow(stack, useWindowsLayouts, 8);

        var rememberLayoutPerApp = CreateToggleSetting(
            _locService.GetString(
                "Settings_RememberLayoutPerApp",
                "Remember keyboard layout per application"),
            _currentSettings.RememberLayoutPerApp,
            value =>
            {
                _currentSettings.RememberLayoutPerApp = value;
                SaveSettings();
            },
            "Languages.RememberLayoutPerApp");
        AddStackRow(stack, rememberLayoutPerApp, 8);

        foreach (InputLanguage lang in InputLanguage.InstalledInputLanguages)
        {
            // Filter ghost layouts from GetKeyboardLayoutList using Preload registry
            string handleHex = ((long)lang.Handle & 0xFFFFFFFF).ToString("x8").ToLower();
            string shortHandle = handleHex.Substring(4);
            
            if (activeKeyboardLayoutIds.Count > 0 && 
                !activeKeyboardLayoutIds.Contains(handleHex) && 
                !activeKeyboardLayoutIds.Contains(handleHex.TrimStart('0')) &&
                !activeKeyboardLayoutIds.Contains(shortHandle))
            {
                continue;
            }

            string name = lang.Culture?.EnglishName ?? lang.LayoutName;
            var layout = new Layout
            {
                Code = lang.Culture?.Name ?? string.Empty,
                Identifier = KeyboardLayoutIdentity.Create(
                    lang.Culture?.Name ?? string.Empty,
                    lang.Handle.ToInt64()),
                DisplayName = name
            };
            bool isActive = !KeyboardLayoutPreferences.IsDisabled(
                layout,
                _currentSettings.DisabledLanguages);

            var card = new CardPanel
            {
                Height = 76,
                MinimumSize = new Size(0, 76),
                Padding = new Padding(12, 8, 12, 8),
                AccessibleName = "Languages.LayoutCard." + handleHex
            };
            var cardLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.Transparent
            };
            cardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
            cardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            cardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            cardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
            cardLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var textLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.Transparent
            };
            textLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 58F));
            textLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 42F));
            var lblName = new Label
            {
                Text = name,
                ForeColor = _textColor,
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.BottomLeft,
                AutoEllipsis = true,
                Margin = Padding.Empty,
                BackColor = Color.Transparent
            };
            var lblLayout = new Label
            {
                Text = _locService.GetString("Settings_KeyboardPrefix", "Keyboard:") + " " + lang.LayoutName,
                ForeColor = Color.Gray,
                Font = new Font("Segoe UI", 9F),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.TopLeft,
                AutoEllipsis = true,
                Margin = Padding.Empty,
                BackColor = Color.Transparent
            };
            textLayout.Controls.Add(lblName, 0, 0);
            textLayout.Controls.Add(lblLayout, 0, 1);

            var sw = new ToggleSwitch
            {
                Checked = isActive,
                Anchor = AnchorStyles.None,
                Margin = Padding.Empty,
                BackColor = card.CardBackColor,
                AccessibleName = "Languages.LayoutToggle." + handleHex
            };
            sw.CheckedChanged += (s, e) =>
            {
                if (sw.Checked)
                    KeyboardLayoutPreferences.Enable(_currentSettings, layout);
                else
                    KeyboardLayoutPreferences.Disable(_currentSettings, layout);
                SaveSettings();
            };

            var lblActive = new Label
            {
                Text = _locService.GetString("Settings_Active", "Active"),
                ForeColor = _accentColor,
                Font = new Font("Segoe UI", 10F),
                AutoSize = true,
                Anchor = AnchorStyles.None,
                Margin = Padding.Empty,
                BackColor = Color.Transparent
            };
            
            string isoCode = lang.Culture?.TwoLetterISOLanguageName.ToUpperInvariant() ?? "??";
            var pnlFlag = new Label
            {
                Text = isoCode,
                Width = 34,
                Height = 24,
                Anchor = AnchorStyles.None,
                Margin = Padding.Empty,
                BackColor = _accentColor,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };

            cardLayout.Controls.Add(pnlFlag, 0, 0);
            cardLayout.Controls.Add(textLayout, 1, 0);
            cardLayout.Controls.Add(lblActive, 2, 0);
            cardLayout.Controls.Add(sw, 3, 0);
            card.Controls.Add(cardLayout);
            AddStackRow(stack, card, 10);
        }

        _tabLanguages.Controls.Add(viewport);
    }

    private void BuildHotkeysTab()
    {
        // The table fits in the fixed settings window. AutoScroll caused WinForms
        // to shift the entire tab when a child received focus, placing the title
        // and table underneath the custom top bar.
        var pnl = new Panel { Dock = DockStyle.Fill };
        var lblTitle = new Label
        {
            Text = _locService.GetString("Settings_Hotkeys", "Global Shortcuts"),
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            Dock = DockStyle.Top,
            Height = 58,
            TextAlign = ContentAlignment.MiddleLeft
        };
        
        var tlp = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 7,
            RowCount = 12,
            CellBorderStyle = TableLayoutPanelCellBorderStyle.Single,
            Padding = new Padding(0, 10, 0, 0)
        };
        
        typeof(TableLayoutPanel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(tlp, true, null);
        
        tlp.SuspendLayout();
        
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26F));
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24.666F));
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 35F));
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24.667F));
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 35F));
        for (var row = 0; row < tlp.RowCount; row++)
            tlp.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24.667F));
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 35F));

        // Header Row
        tlp.Controls.Add(new Label { Text = _locService.GetString("Settings_Action", "Action"), ForeColor = Color.Gray, Font = new Font("Segoe UI", 10, FontStyle.Bold), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        tlp.Controls.Add(new Label { Text = _locService.GetString("Settings_Set1", "Set 1"), ForeColor = Color.Gray, Font = new Font("Segoe UI", 10, FontStyle.Bold), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 1, 0);
        
        var chkAll1 = new CheckBox { CheckAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill, Checked = true };
        chkAll1.CheckedChanged += (s, e) => ToggleSet(1, chkAll1.Checked, tlp);
        tlp.Controls.Add(chkAll1, 2, 0);
        
        tlp.Controls.Add(new Label { Text = _locService.GetString("Settings_Set2", "Set 2"), ForeColor = Color.Gray, Font = new Font("Segoe UI", 10, FontStyle.Bold), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 3, 0);
        
        var chkAll2 = new CheckBox { CheckAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill, Checked = true };
        chkAll2.CheckedChanged += (s, e) => ToggleSet(2, chkAll2.Checked, tlp);
        tlp.Controls.Add(chkAll2, 4, 0);
        
        tlp.Controls.Add(new Label { Text = _locService.GetString("Settings_Set3", "Set 3"), ForeColor = Color.Gray, Font = new Font("Segoe UI", 10, FontStyle.Bold), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 5, 0);
        
        var chkAll3 = new CheckBox { CheckAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill, Checked = true };
        chkAll3.CheckedChanged += (s, e) => ToggleSet(3, chkAll3.Checked, tlp);
        tlp.Controls.Add(chkAll3, 6, 0);

        AddTlpRow(tlp, 1, "FixLayout", _locService.GetString("Settings_CancelConversion", "Cancel Conversion"), "Scroll", "Pause", "Ctrl+`");
        AddTlpRow(tlp, 2, "FixLayoutSelected", _locService.GetString("Settings_ChangeLayoutSelected", "Change Layout (Selected)"), "Shift+Scroll", "Shift+Pause", "Ctrl+Shift+`");
        AddTlpRow(tlp, 3, "ChangeCase", _locService.GetString("Settings_ChangeCaseSelected", "Change Case (Selected)"), "Alt+Scroll", "Alt+Pause", "Alt+`");
        AddTlpRow(tlp, 4, "Transliterate", _locService.GetString("Settings_TransliterateSelected", "Transliterate (Selected)"), "Ctrl+Alt+Scroll", "Ctrl+Alt+Pause", "Ctrl+Alt+`");
        AddTlpRow(tlp, 5, "Translate1", _locService.GetString("Settings_TranslateLang1", "Translate to Lang 1"), "Alt+Shift+T", "", "");
        AddTlpRow(tlp, 6, "Translate2", _locService.GetString("Settings_TranslateLang2", "Translate to Lang 2 (En)"), "Alt+T", "", "");
        AddTlpRow(tlp, 7, "Translate3", _locService.GetString("Settings_TranslateLang3", "Translate to Lang 3"), "Ctrl+Alt+T", "", "");
        AddTlpRow(tlp, 8, "OpenTranslator", _locService.GetString("Settings_OpenTranslator", "Open Translator"), "Ctrl+Alt+Space", "", "");
        AddTlpRow(tlp, 9, "Undo", _locService.GetString("Settings_UndoAutoCorrection", "Undo last auto-correction"), "Ctrl+Shift+Backspace", "", "");
        AddTlpRow(tlp, 10, "QuickActionPalette", _locService.GetString("Settings_QuickActionPalette", "Quick Action Palette"), "Ctrl+Alt+A", "", "");
        AddTlpRow(tlp, 11, "Proofread", _locService.GetString("Settings_Proofread", "Proofread & fix grammar (Selected)"), "Ctrl+Alt+R", "", "");

        tlp.ResumeLayout(false);
        tlp.PerformLayout();

        var tableHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            AccessibleName = "Hotkeys.TableHost"
        };
        tableHost.Controls.Add(tlp);
        pnl.Controls.Add(tableHost);
        pnl.Controls.Add(lblTitle);
        _tabHotkeys.Controls.Add(pnl);
    }
    
    private void AddTlpRow(TableLayoutPanel tlp, int row, string action, string title, string hk1, string hk2, string hk3)
    {
        var lbl = new Label { Text = title, ForeColor = _textColor, Font = new Font("Segoe UI", 10), AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        tlp.Controls.Add(lbl, 0, row);

        AssignTlpCell(tlp, action, title, hk1, 1, 1, 2, row);
        AssignTlpCell(tlp, action, title, hk2, 2, 3, 4, row);
        AssignTlpCell(tlp, action, title, hk3, 3, 5, 6, row);
    }

    private void AssignTlpCell(TableLayoutPanel tlp, string action, string actionTitle, string expectedHotkey, int preset, int textCol, int chkCol, int row)
    {
        var config = _currentSettings.HotkeyConfigs.FirstOrDefault(c => c.Action == action && c.Preset == preset);
        if (config == null && action == "FixLayoutSelected")
        {
            config = _currentSettings.HotkeyConfigs.FirstOrDefault(c => c.Action == "FixLayout" && c.Hotkey.Contains("Shift") && c.Preset == preset);
            if (config != null) config.Action = "FixLayoutSelected";
        }
        if (config == null)
        {
            config = new HotkeyConfig
            {
                Action = action,
                Hotkey = expectedHotkey,
                Preset = preset,
                Enabled = !string.IsNullOrWhiteSpace(expectedHotkey)
            };
            _currentSettings.HotkeyConfigs.Add(config);
        }

        var btn = new HotkeyBadgeButton
        {
            Text = config.Hotkey,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9F),
            MinimumSize = new Size(0, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            IsDarkTheme = _bgColor == Color.FromArgb(28, 28, 30),
            TextAlign = ContentAlignment.MiddleLeft,
            Cursor = Cursors.Hand,
            Margin = new Padding(2)
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.Click += (s, e) =>
        {
            using var editor = new HotkeyEditorForm(config.Hotkey, actionTitle, _locService);
            if (editor.ShowDialog(this) == DialogResult.OK)
            {
                if (HasHotkeyConflict(config, editor.ResultHotkey))
                {
                    ShowHotkeyConflict(editor.ResultHotkey);
                    return;
                }
                config.Hotkey = editor.ResultHotkey;
                btn.Text = config.Hotkey;
                SaveSettings();
            }
        };

        var chk = new CheckBox { Checked = config.Enabled, CheckAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill, Tag = config };
        chk.CheckedChanged += (s, e) =>
        {
            if (chk.Checked && HasHotkeyConflict(config, config.Hotkey))
            {
                ShowHotkeyConflict(config.Hotkey);
                chk.Checked = false;
                return;
            }

            config.Enabled = chk.Checked;
            SaveSettings();
        };

        tlp.Controls.Add(btn, textCol, row);
        tlp.Controls.Add(chk, chkCol, row);
    }

    private bool HasHotkeyConflict(HotkeyConfig current, string hotkey)
    {
        var candidate = HotkeyCombo.Parse(hotkey);
        return _currentSettings.HotkeyConfigs.Any(other =>
            !ReferenceEquals(other, current) &&
            other.Enabled &&
            candidate.Matches(HotkeyCombo.Parse(other.Hotkey)));
    }

    private void ShowHotkeyConflict(string hotkey) => MessageBox.Show(
        this,
        _locService.GetString(
            "Settings_HotkeyConflictMessage",
            "This shortcut is already assigned to another enabled action.") + $"\n\n{hotkey}",
        _locService.GetString("Settings_HotkeyConflictTitle", "Shortcut conflict"),
        MessageBoxButtons.OK,
        MessageBoxIcon.Warning);

    private void ToggleSet(int preset, bool enable, TableLayoutPanel tlp)
    {
        int chkCol = preset == 1 ? 2 : (preset == 2 ? 4 : 6);
        for (int r = 1; r < tlp.RowCount; r++)
        {
            var control = tlp.GetControlFromPosition(chkCol, r);
            if (control is CheckBox chk)
            {
                chk.Checked = enable;
            }
        }
    }

    private ListBox _lstExceptions = null!;
    private ListBox _lstAutoConversionExceptions = null!;

    private void BuildExceptionsTab()
    {
        var lblTitle = new Label
        {
            Text = _locService.GetString("Settings_Exceptions", "App Exceptions"),
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 58));

        var allActionsPanel = CreateProcessExceptionEditor(
            _locService.GetString("Settings_AllActionsExclusions", "All LayoutFix actions"),
            _locService.GetString(
                "Settings_AppExceptionsDescription",
                "Manual hotkeys and automatic correction stay disabled in these processes."),
            _currentSettings.BlacklistedProcesses,
            "GlobalProcessExclusions",
            includeRestoreDefaults: false,
            out _lstExceptions);

        var autoCorrectionPanel = CreateProcessExceptionEditor(
            _locService.GetString("Settings_AutoCorrectionExclusions", "Automatic correction only"),
            _locService.GetString(
                "Settings_AutoCorrectionExclusionsDescription",
                "Typing is never changed automatically in these processes. Manual hotkeys remain available."),
            _currentSettings.AutoConversionBlacklistedProcesses,
            "AutoCorrectionProcessExclusions",
            includeRestoreDefaults: true,
            out _lstAutoConversionExceptions);

        layout.Controls.Add(lblTitle, 0, 0);
        layout.Controls.Add(allActionsPanel, 0, 1);
        layout.Controls.Add(autoCorrectionPanel, 0, 2);
        _tabExceptions.Controls.Add(layout);
    }

    private Panel CreateProcessExceptionEditor(
        string title,
        string description,
        List<string> processes,
        string accessiblePrefix,
        bool includeRestoreDefaults,
        out ListBox listBox)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(12),
            Margin = new Padding(0, 0, 0, 10)
        };
        var lblSectionTitle = new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 3),
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 11, FontStyle.Bold)
        };
        var lblDescription = new Label
        {
            Text = description,
            Dock = DockStyle.Fill,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8),
            ForeColor = Color.Gray,
            Font = new Font("Segoe UI", 9)
        };
        var actions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = includeRestoreDefaults ? 2 : 1,
            Padding = Padding.Empty,
            Margin = new Padding(0, 8, 0, 0),
            AccessibleName = accessiblePrefix + ".Actions"
        };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (includeRestoreDefaults)
            actions.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var txtAdd = new TextBox
        {
            Dock = DockStyle.Fill,
            MinimumSize = new Size(120, 0),
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 10),
            Margin = new Padding(0, 3, 8, 3),
            AccessibleName = accessiblePrefix + ".Input"
        };
        var btnAdd = CreateExceptionButton(
            _locService.GetString("Settings_Add", "Add"),
            _accentColor,
            accessiblePrefix + ".Add");
        var btnRemove = CreateExceptionButton(
            _locService.GetString("Settings_Remove", "Remove"),
            Color.FromArgb(200, 50, 50),
            accessiblePrefix + ".Remove");

        listBox = new ListBox
        {
            Dock = DockStyle.Fill,
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 10),
            AccessibleName = accessiblePrefix + ".List"
        };
        foreach (var process in processes)
            listBox.Items.Add(process);
        var editorList = listBox;

        void AddProcess()
        {
            var process = txtAdd.Text.Trim();
            if (process.Length == 0 || processes.Contains(process, StringComparer.OrdinalIgnoreCase))
                return;

            processes.Add(process);
            editorList.Items.Add(process);
            txtAdd.Clear();
            SaveSettings();
        }

        btnAdd.Click += (_, _) => AddProcess();
        txtAdd.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;

            AddProcess();
            e.Handled = true;
            e.SuppressKeyPress = true;
        };
        btnRemove.Click += (_, _) =>
        {
            if (editorList.SelectedItem is not string process)
                return;

            processes.Remove(process);
            editorList.Items.Remove(process);
            SaveSettings();
        };

        actions.Controls.Add(txtAdd, 0, 0);
        actions.Controls.Add(btnAdd, 1, 0);
        actions.Controls.Add(btnRemove, 2, 0);
        if (includeRestoreDefaults)
        {
            var btnRestore = CreateExceptionButton(
                _locService.GetString("Settings_RestoreSafetyDefaults", "Restore safety defaults"),
                Color.FromArgb(72, 72, 76),
                accessiblePrefix + ".RestoreDefaults",
                width: 240);
            btnRestore.Anchor = AnchorStyles.Left;
            btnRestore.Margin = new Padding(0, 5, 0, 0);
            btnRestore.Click += (_, _) =>
            {
                var changed = false;
                foreach (var process in AppSettings.DefaultAutoConversionBlacklistedProcesses)
                {
                    if (processes.Contains(process, StringComparer.OrdinalIgnoreCase))
                        continue;

                    processes.Add(process);
                    editorList.Items.Add(process);
                    changed = true;
                }

                if (changed)
                    SaveSettings();
            };
            actions.Controls.Add(btnRestore, 0, 1);
            actions.SetColumnSpan(btnRestore, 3);
        }

        var editorLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        editorLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        editorLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        editorLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        editorLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        editorLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        editorList.Margin = Padding.Empty;
        editorLayout.Controls.Add(lblSectionTitle, 0, 0);
        editorLayout.Controls.Add(lblDescription, 0, 1);
        editorLayout.Controls.Add(editorList, 0, 2);
        editorLayout.Controls.Add(actions, 0, 3);
        panel.Controls.Add(editorLayout);
        return panel;
    }

    private static Button CreateExceptionButton(
        string text,
        Color backColor,
        string accessibleName,
        int width = 80)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(width, 28),
            Height = 28,
            BackColor = backColor,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            AccessibleName = accessibleName,
            Margin = new Padding(5, 0, 0, 0),
            Anchor = AnchorStyles.None
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private ListBox _lstUserExceptions = null!;
    private TextBox _txtAddDict = null!;
    private ListView _lstUserAutocorrect = null!;
    private void BuildDictionaryTab()
    {
        var pnl = new Panel { Dock = DockStyle.Fill };
        var lblTitle = new Label
        {
            Text = _locService.GetString("Settings_Dict", "Dictionary"),
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            Dock = DockStyle.Top,
            Height = 58,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var columns = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(0, 12, 0, 0)
        };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));

        var exceptionsGroup = new GroupBox
        {
            Text = _locService.GetString("Settings_DictionaryExceptions", "Never auto-correct"),
            Dock = DockStyle.Fill,
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 11),
            Padding = new Padding(10),
            Margin = new Padding(0, 0, 6, 0)
        };
        var exceptionsPanel = new Panel { Dock = DockStyle.Fill };
        var pnlAdd = new TableLayoutPanel { Dock = DockStyle.Top, Height = 50, ColumnCount = 3 };
        pnlAdd.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pnlAdd.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48));
        pnlAdd.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48));
        _txtAddDict = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 6, 6), BackColor = _sidebarColor, ForeColor = _textColor, Font = new Font("Segoe UI", 11) };
        var btnAdd = new Button { Text = "+", Dock = DockStyle.Fill, Margin = new Padding(0, 5, 6, 5), BackColor = _accentColor, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        btnAdd.FlatAppearance.BorderSize = 0;
        
        btnAdd.Click += (s, e) =>
        {
            string w = _txtAddDict.Text.Trim().ToLower();
            if (!string.IsNullOrEmpty(w) && !_currentSettings.UserExceptions.Contains(w, StringComparer.OrdinalIgnoreCase))
            {
                _currentSettings.UserExceptions.Add(w);
                _lstUserExceptions.Items.Add(w);
                _txtAddDict.Clear();
                SaveSettings();
            }
        };

        var btnRemove = new Button { Text = "−", Dock = DockStyle.Fill, Margin = new Padding(0, 5, 0, 5), BackColor = Color.FromArgb(200, 50, 50), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        btnRemove.FlatAppearance.BorderSize = 0;
        btnRemove.Click += (s, e) =>
        {
            if (_lstUserExceptions.SelectedItem is string w)
            {
                _currentSettings.UserExceptions.Remove(w);
                _lstUserExceptions.Items.Remove(w);
                SaveSettings();
            }
        };

        pnlAdd.Controls.Add(_txtAddDict, 0, 0);
        pnlAdd.Controls.Add(btnAdd, 1, 0);
        pnlAdd.Controls.Add(btnRemove, 2, 0);

        _lstUserExceptions = new ListBox { Dock = DockStyle.Fill, BackColor = _sidebarColor, ForeColor = _textColor, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 12) };
        foreach (var w in _currentSettings.UserExceptions) _lstUserExceptions.Items.Add(w);

        var pnlList = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0) };
        pnlList.Controls.Add(_lstUserExceptions);

        exceptionsPanel.Controls.Add(pnlList);
        exceptionsPanel.Controls.Add(pnlAdd);
        exceptionsGroup.Controls.Add(exceptionsPanel);

        var autocorrectGroup = new GroupBox
        {
            Text = _locService.GetString("Settings_CustomReplacements", "Custom replacements"),
            Dock = DockStyle.Fill,
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 11),
            Padding = new Padding(10),
            Margin = new Padding(6, 0, 0, 0)
        };
        var autocorrectPanel = new Panel { Dock = DockStyle.Fill };
        var autocorrectAddPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 70,
            ColumnCount = 3,
            RowCount = 2
        };
        autocorrectAddPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        autocorrectAddPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        autocorrectAddPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var sourceLabel = new Label
        {
            Text = _locService.GetString("Settings_ReplaceFrom", "Typed text"),
            ForeColor = _textColor,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.BottomLeft
        };
        var replacementLabel = new Label
        {
            Text = _locService.GetString("Settings_ReplaceWith", "Replacement"),
            ForeColor = _textColor,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.BottomLeft
        };
        var sourceText = new TextBox { Dock = DockStyle.Fill, BackColor = _sidebarColor, ForeColor = _textColor };
        var replacementText = new TextBox { Dock = DockStyle.Fill, BackColor = _sidebarColor, ForeColor = _textColor };
        var addReplacement = new Button
        {
            Text = _locService.GetString("Settings_Add", "Add"),
            Dock = DockStyle.Fill,
            BackColor = _accentColor,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(8, 3, 0, 3),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(112, 0)
        };
        addReplacement.FlatAppearance.BorderSize = 0;
        autocorrectAddPanel.Controls.Add(sourceLabel, 0, 0);
        autocorrectAddPanel.Controls.Add(replacementLabel, 1, 0);
        autocorrectAddPanel.Controls.Add(sourceText, 0, 1);
        autocorrectAddPanel.Controls.Add(replacementText, 1, 1);
        autocorrectAddPanel.Controls.Add(addReplacement, 2, 1);

        _lstUserAutocorrect = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            BorderStyle = BorderStyle.None
        };
        _lstUserAutocorrect.Columns.Add(_locService.GetString("Settings_ReplaceFrom", "Typed text"), 180);
        _lstUserAutocorrect.Columns.Add(_locService.GetString("Settings_ReplaceWith", "Replacement"), 220);
        _lstUserAutocorrect.SizeChanged += (_, _) =>
        {
            var availableWidth = Math.Max(120, _lstUserAutocorrect.ClientSize.Width - 24);
            _lstUserAutocorrect.Columns[0].Width = (int)(availableWidth * 0.42);
            _lstUserAutocorrect.Columns[1].Width = availableWidth - _lstUserAutocorrect.Columns[0].Width;
        };

        void RefreshAutocorrectList()
        {
            _lstUserAutocorrect.BeginUpdate();
            _lstUserAutocorrect.Items.Clear();
            foreach (var pair in _currentSettings.UserAutocorrect.OrderBy(pair => pair.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                var item = new ListViewItem(pair.Key) { Tag = pair.Key };
                item.SubItems.Add(pair.Value);
                _lstUserAutocorrect.Items.Add(item);
            }
            _lstUserAutocorrect.EndUpdate();
        }

        addReplacement.Click += (_, _) =>
        {
            var source = sourceText.Text.Trim().ToLowerInvariant();
            var replacement = replacementText.Text.Trim();
            if (source.Length == 0 || replacement.Length == 0)
                return;

            _currentSettings.UserAutocorrect[source] = replacement;
            sourceText.Clear();
            replacementText.Clear();
            RefreshAutocorrectList();
            SaveSettings();
        };

        var removeReplacement = new Button
        {
            Text = _locService.GetString("Settings_RemoveSelected", "Remove selected"),
            Dock = DockStyle.Bottom,
            Height = 32,
            BackColor = Color.FromArgb(200, 50, 50),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        removeReplacement.FlatAppearance.BorderSize = 0;
        removeReplacement.Click += (_, _) =>
        {
            if (_lstUserAutocorrect.SelectedItems.Count == 0 ||
                _lstUserAutocorrect.SelectedItems[0].Tag is not string source)
            {
                return;
            }

            _currentSettings.UserAutocorrect.Remove(source);
            RefreshAutocorrectList();
            SaveSettings();
        };

        RefreshAutocorrectList();
        void RefreshExceptionsList()
        {
            _lstUserExceptions.BeginUpdate();
            _lstUserExceptions.Items.Clear();
            foreach (var w in _currentSettings.UserExceptions)
                _lstUserExceptions.Items.Add(w);
            _lstUserExceptions.EndUpdate();
        }

        var snippetHint = new Label
        {
            Text = _locService.GetString(
                "Settings_SnippetHint",
                "Supports \\n newlines and {date}, {time}, {datetime}, {clipboard}"),
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 20,
            ForeColor = Color.Gray,
            Font = new Font("Segoe UI", 8.5F),
            Padding = new Padding(0, 2, 0, 2)
        };

        autocorrectPanel.Controls.Add(_lstUserAutocorrect);
        autocorrectPanel.Controls.Add(removeReplacement);
        autocorrectPanel.Controls.Add(snippetHint);
        autocorrectPanel.Controls.Add(autocorrectAddPanel);
        autocorrectGroup.Controls.Add(autocorrectPanel);

        columns.Controls.Add(exceptionsGroup, 0, 0);
        columns.Controls.Add(autocorrectGroup, 1, 0);
        var syncPanel = CreateDictionarySyncPanel(() =>
        {
            RefreshExceptionsList();
            RefreshAutocorrectList();
        });
        pnl.Controls.Add(columns);
        pnl.Controls.Add(syncPanel);
        pnl.Controls.Add(lblTitle);
        _tabDict.Controls.Add(pnl);
    }

    private CardPanel CreateDictionarySyncPanel(Action refreshDictionaryLists)
    {
        var card = new CardPanel
        {
            Dock = DockStyle.Bottom,
            Height = 114,
            Margin = new Padding(0, 10, 0, 0),
            Padding = new Padding(12, 8, 12, 8),
            AccessibleName = "Dictionary.ProfileSync"
        };

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

        var headerRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var lblSyncTitle = new Label
        {
            Text = _locService.GetString("Settings_ProfileSyncTitle", "Profile & dictionary sync"),
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 10, 0),
            BackColor = Color.Transparent
        };
        var lblSyncStatus = new Label
        {
            ForeColor = Color.Gray,
            Font = new Font("Segoe UI", 9F),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            BackColor = Color.Transparent,
            AccessibleName = "Dictionary.ProfileSync.Status"
        };

        Button MakeSyncButton(string text, string accessibleName, bool primary = true)
        {
            var button = new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowOnly,
                MinimumSize = new Size(88, 30),
                Height = 30,
                Margin = new Padding(6, 4, 0, 4),
                Padding = new Padding(8, 0, 8, 0),
                BackColor = primary ? _accentColor : _sidebarColor,
                ForeColor = primary ? Color.White : _textColor,
                FlatStyle = FlatStyle.Flat,
                Anchor = AnchorStyles.Right,
                AccessibleName = accessibleName
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        var btnExport = MakeSyncButton(
            _locService.GetString("Settings_ExportProfile", "Export..."),
            "Dictionary.ProfileSync.Export",
            primary: false);
        var btnImport = MakeSyncButton(
            _locService.GetString("Settings_ImportProfile", "Import..."),
            "Dictionary.ProfileSync.Import",
            primary: false);

        headerRow.Controls.Add(lblSyncTitle, 0, 0);
        headerRow.Controls.Add(lblSyncStatus, 1, 0);
        headerRow.Controls.Add(btnExport, 2, 0);
        headerRow.Controls.Add(btnImport, 3, 0);

        var folderRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var txtSyncFolder = new TextBox
        {
            Text = _currentSettings.ProfileSyncDirectory,
            PlaceholderText = _locService.GetString(
                "Settings_ProfileSyncFolderPlaceholder",
                "Sync folder (OneDrive, Google Drive, or network folder)"),
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 6, 6),
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            BorderStyle = BorderStyle.FixedSingle,
            AccessibleName = "Dictionary.ProfileSync.Folder"
        };
        var btnBrowseSync = MakeSyncButton(
            _locService.GetString("Settings_Browse", "Browse..."),
            "Dictionary.ProfileSync.Browse",
            primary: false);
        var btnSyncNow = MakeSyncButton(
            _locService.GetString("Settings_SyncNow", "Sync now"),
            "Dictionary.ProfileSync.SyncNow");
        var btnClearSync = MakeSyncButton(
            _locService.GetString("Settings_Clear", "Clear"),
            "Dictionary.ProfileSync.Clear",
            primary: false);

        void RunFolderSync(string directory)
        {
            _currentSettings.ProfileSyncDirectory = directory.Trim();
            var result = _profileSyncService.TrySyncWithFolder(_currentSettings, forceMerge: true);
            if (!result.Succeeded)
            {
                lblSyncStatus.Text = _locService.GetString(
                    "Settings_ProfileSyncError",
                    "Sync folder unavailable.");
                SaveSettings();
                return;
            }

            if (result.SettingsChanged)
                refreshDictionaryLists();
            SaveSettings();
            lblSyncStatus.Text = _locService.GetString(
                "Settings_ProfileSyncSuccess",
                "Synced successfully.");
        }

        btnBrowseSync.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = _locService.GetString(
                    "Settings_ProfileSyncBrowseTitle",
                    "Select a folder for LayoutFix profile & dictionary sync"),
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            txtSyncFolder.Text = dialog.SelectedPath;
            RunFolderSync(dialog.SelectedPath);
        };
        btnSyncNow.Click += (_, _) => RunFolderSync(txtSyncFolder.Text);
        btnClearSync.Click += (_, _) =>
        {
            txtSyncFolder.Clear();
            _currentSettings.ProfileSyncDirectory = string.Empty;
            lblSyncStatus.Text = _locService.GetString(
                "Settings_ProfileSyncCleared",
                "Folder sync disabled.");
            SaveSettings();
        };

        btnExport.Click += (_, _) =>
        {
            using var dialog = new System.Windows.Forms.SaveFileDialog
            {
                Filter = "JSON files (*.json)|*.json",
                FileName = ProfileSyncService.SyncFileName,
                Title = _locService.GetString("Settings_ExportProfileTitle", "Export LayoutFix profile")
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            try
            {
                _profileSyncService.ExportToFile(dialog.FileName, _currentSettings);
                lblSyncStatus.Text = _locService.GetString("Settings_ExportSuccess", "Profile exported.");
            }
            catch (Exception ex)
            {
                _logger.LogError("Failed to export LayoutFix profile", ex);
                lblSyncStatus.Text = _locService.GetString("Settings_ProfileSyncError", "Sync folder unavailable.");
            }
        };

        btnImport.Click += (_, _) =>
        {
            using var dialog = new System.Windows.Forms.OpenFileDialog
            {
                Filter = "JSON files (*.json)|*.json",
                Title = _locService.GetString("Settings_ImportProfileTitle", "Import LayoutFix profile")
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            try
            {
                _profileSyncService.ImportFromFile(dialog.FileName, _currentSettings, mergeCollections: true);
                refreshDictionaryLists();
                SaveSettings();
                lblSyncStatus.Text = _locService.GetString("Settings_ImportSuccess", "Profile imported.");
            }
            catch (Exception ex)
            {
                _logger.LogError("Failed to import LayoutFix profile", ex);
                lblSyncStatus.Text = _locService.GetString("Settings_ProfileSyncError", "Sync folder unavailable.");
            }
        };

        folderRow.Controls.Add(txtSyncFolder, 0, 0);
        folderRow.Controls.Add(btnBrowseSync, 1, 0);
        folderRow.Controls.Add(btnSyncNow, 2, 0);
        folderRow.Controls.Add(btnClearSync, 3, 0);

        root.Controls.Add(headerRow, 0, 0);
        root.Controls.Add(folderRow, 0, 1);
        card.Controls.Add(root);
        return card;
    }

    private void BuildTranslateTab()
    {
        var viewport = CreateSettingsViewport(out var stack);
        AddStackRow(stack, CreatePageTitle(
            _locService.GetString("Settings_Translate", "Auto-Translate")), 8);

        var lblNote = new Label
        {
            Text = _locService.GetString("Settings_GoogleTranslateNote", "⚠️ Online mode uses the billed Google Cloud Translation API and sends selected text to Google."),
            ForeColor = Color.Orange,
            Font = new Font("Segoe UI", 10, FontStyle.Italic),
            AutoSize = true,
            MaximumSize = new Size(860, 0),
            AccessibleName = "Translation.OnlinePrivacyNote"
        };
        AddStackRow(stack, lblNote, 10);

        var hasTranslationCredential = false;
        try
        {
            hasTranslationCredential = _translationCredentials.HasApiKey;
        }
        catch (Exception exception)
        {
            _logger.LogError("Failed to inspect the translation API credential", exception);
        }
        TableLayoutPanel? onlineSetting = null;

        var credentialLabel = new Label
        {
            Text = _locService.GetString("Settings_GoogleCloudApiKey", "Google Cloud API key"),
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 10F),
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = Padding.Empty
        };
        var credentialInput = new TextBox
        {
            Dock = DockStyle.Fill,
            MinimumSize = new Size(180, 0),
            Margin = new Padding(12, 7, 12, 7),
            UseSystemPasswordChar = true,
            MaxLength = 256,
            PlaceholderText = hasTranslationCredential
                ? _locService.GetString("Settings_ApiKeyStored", "Stored securely in Windows")
                : _locService.GetString("Settings_ApiKeyMissing", "Required for online translation"),
            AccessibleName = "Translation.ApiKey"
        };
        var saveCredential = new Button
        {
            Text = _locService.GetString("Settings_SaveApiKey", "Save key"),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(104, 32),
            FlatStyle = FlatStyle.Flat,
            ForeColor = _textColor,
            BackColor = _sidebarColor,
            Anchor = AnchorStyles.None,
            Margin = new Padding(0, 4, 8, 4),
            AccessibleName = "Translation.ApiKeySave"
        };
        var removeCredential = new Button
        {
            Text = _locService.GetString("Settings_RemoveApiKey", "Remove"),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(104, 32),
            FlatStyle = FlatStyle.Flat,
            ForeColor = _textColor,
            BackColor = _sidebarColor,
            Enabled = hasTranslationCredential,
            TabStop = hasTranslationCredential,
            Anchor = AnchorStyles.None,
            Margin = new Padding(0, 4, 0, 4),
            AccessibleName = "Translation.ApiKeyRemove"
        };
        var credentialPanel = new TableLayoutPanel
        {
            Height = 44,
            MinimumSize = new Size(0, 44),
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            AccessibleName = "Translation.CredentialRow"
        };
        credentialPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        credentialPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        credentialPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        credentialPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        credentialPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        saveCredential.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(credentialInput.Text)) return;
            try
            {
                _translationCredentials.SaveApiKey(credentialInput.Text);
                credentialInput.Clear();
                credentialInput.PlaceholderText = _locService.GetString(
                    "Settings_ApiKeyStored",
                    "Stored securely in Windows");
                hasTranslationCredential = true;
                removeCredential.Enabled = true;
                removeCredential.TabStop = true;
            }
            catch (Exception exception)
            {
                _logger.LogError("Failed to save the translation API credential", exception);
                MessageBox.Show(
                    this,
                    _locService.GetString("Settings_ApiKeySaveError", "The API key could not be saved securely."),
                    "LayoutFix",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        };
        removeCredential.Click += (_, _) =>
        {
            if (!hasTranslationCredential)
                return;

            try
            {
                _translationCredentials.SaveApiKey(null);
                credentialInput.Clear();
                credentialInput.PlaceholderText = _locService.GetString(
                    "Settings_ApiKeyMissing",
                    "Required for online translation");
                hasTranslationCredential = false;
                removeCredential.Enabled = false;
                removeCredential.TabStop = false;
                _currentSettings.OnlineTranslationEnabled = false;
                var onlineSwitch = onlineSetting?.Controls.OfType<ToggleSwitch>().FirstOrDefault();
                if (onlineSwitch != null) onlineSwitch.Checked = false;
                SaveSettings();
            }
            catch (Exception exception)
            {
                _logger.LogError("Failed to remove the translation API credential", exception);
                MessageBox.Show(
                    this,
                    _locService.GetString("Settings_ApiKeyRemoveError", "The API key could not be removed."),
                    "LayoutFix",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        };
        credentialPanel.Controls.Add(credentialLabel, 0, 0);
        credentialPanel.Controls.Add(credentialInput, 1, 0);
        credentialPanel.Controls.Add(saveCredential, 2, 0);
        credentialPanel.Controls.Add(removeCredential, 3, 0);
        AddStackRow(stack, credentialPanel, 4);

        onlineSetting = CreateToggleSetting(
            _locService.GetString("Settings_EnableOnlineTranslation", "Allow online translation through Google Cloud"),
            _currentSettings.OnlineTranslationEnabled,
            v => { _currentSettings.OnlineTranslationEnabled = v; SaveSettings(); },
            "Translation.Online");
        AddStackRow(stack, onlineSetting);

        var tsOffline = CreateToggleSetting(
            _locService.GetString("Settings_UseOfflineModel", "Use local offline model (No internet)"),
            _currentSettings.UseOfflineTranslation,
            v => { _currentSettings.UseOfflineTranslation = v; SaveSettings(); },
            "Translation.Offline");
        AddStackRow(stack, tsOffline);

        var tsHistory = CreateToggleSetting(
            _locService.GetString(
                "Settings_SaveHistoryLocally",
                "Save translation history locally (contains your text)"),
            _currentSettings.TranslationHistoryEnabled,
            v => { _currentSettings.TranslationHistoryEnabled = v; SaveSettings(); },
            "Translation.History");
        AddStackRow(stack, tsHistory, 6);

        var clearHistory = new Button
        {
            Text = _locService.GetString("Settings_ClearTranslationHistory", "Clear saved translation history"),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(280, 30),
            FlatStyle = FlatStyle.Flat,
            ForeColor = _textColor,
            BackColor = _sidebarColor,
            Dock = DockStyle.Left,
            AccessibleName = "Translation.ClearHistory"
        };
        clearHistory.Click += async (_, _) =>
        {
            var confirmation = MessageBox.Show(
                this,
                _locService.GetString("Settings_ClearHistoryConfirmation", "Delete all locally saved translations?"),
                _locService.GetString("Settings_ClearTranslationHistory", "Clear saved translation history"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirmation != DialogResult.Yes)
                return;

            try
            {
                await _translationHistoryService.ClearHistoryAsync();
            }
            catch (Exception exception)
            {
                _logger.LogError("Failed to clear translation history", exception);
                MessageBox.Show(
                    this,
                    _locService.GetString("Settings_ClearHistoryError", "Translation history could not be deleted."),
                    "LayoutFix",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        };
        var clearHistoryRow = new Panel { Height = 38, MinimumSize = new Size(0, 38) };
        clearHistoryRow.Controls.Add(clearHistory);
        AddStackRow(stack, clearHistoryRow, 6);

        var lblModel = new Label
        {
            Text = _locService.GetString("Settings_ModelSelection", "Model selection:"),
            Font = new Font("Segoe UI", 10F),
            AutoSize = true,
            ForeColor = _textColor,
            Anchor = AnchorStyles.Left,
            Margin = Padding.Empty
        };
        var cmbModel = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Fill,
            MinimumSize = new Size(300, 0),
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            Margin = new Padding(12, 7, 0, 7),
            AccessibleName = "Translation.Model"
        };
        cmbModel.Items.Add(new { Id = "light", Name = _locService.GetString("Settings_ModelLight", "Light Qwen 0.5B (398 MB, 4 languages)") });
        cmbModel.Items.Add(new { Id = "alma", Name = _locService.GetString("Settings_ModelAlma", "Specialized ALMA 7B (4.08 GB, 6 languages)") });
        cmbModel.Items.Add(new { Id = "pro", Name = _locService.GetString("Settings_ModelQwenPro", "Balanced Qwen2.5 1.5B (1.12 GB, 5 languages)") });
        cmbModel.ValueMember = "Id";
        cmbModel.DisplayMember = "Name";

        cmbModel.SelectedIndex = _currentSettings.OfflineModelType == "pro" ? 2 : (_currentSettings.OfflineModelType == "alma" ? 1 : 0);
        var modelRow = new TableLayoutPanel
        {
            Height = 44,
            MinimumSize = new Size(0, 44),
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            AccessibleName = "Translation.ModelRow"
        };
        modelRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        modelRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        modelRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        modelRow.Controls.Add(lblModel, 0, 0);
        modelRow.Controls.Add(cmbModel, 1, 0);
        AddStackRow(stack, modelRow, 2);

        var lblModelCapabilities = new Label
        {
            AutoSize = true,
            ForeColor = Color.Gray,
            AccessibleName = "Translation.ModelCapabilities"
        };

        var downloadService = _modelDownloadService;
        
        var btnDownload = new Button
        {
            Width = 200,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(200, 32),
            FlatStyle = FlatStyle.Flat,
            ForeColor = _textColor,
            BackColor = _sidebarColor,
            Anchor = AnchorStyles.None,
            Margin = new Padding(0, 4, 12, 4),
            AccessibleName = "Translation.ModelDownload"
        };
        var progressDownload = new ProgressBar
        {
            Dock = DockStyle.Fill,
            Height = 10,
            Visible = false,
            Margin = new Padding(0, 15, 12, 15)
        };
        var btnCancelDownload = new Button
        {
            Text = _locService.GetString("Common_Cancel", "Cancel"),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(110, 32),
            FlatStyle = FlatStyle.Flat,
            ForeColor = _textColor,
            BackColor = _sidebarColor,
            Visible = false,
            Anchor = AnchorStyles.None,
            Margin = new Padding(0, 4, 0, 4)
        };
        CancellationTokenSource? activeDownloadCancellation = null;
        var selectedModelIsDownloaded = false;
        
        Action updateDownloadButton = () => {
            string modelType = (cmbModel.SelectedItem as dynamic)?.Id ?? "light";
            var descriptor = OfflineModelCatalog.Get(modelType);
            string path = OfflineModelLocator.GetModelPath(modelType);
            
            selectedModelIsDownloaded = downloadService.IsModelDownloaded(path, descriptor);
            if (selectedModelIsDownloaded) {
                btnDownload.Text = _locService.GetString("Settings_ModelDownloaded", "Model Downloaded");
                btnDownload.Enabled = true;
                btnDownload.TabStop = false;
            } else {
                btnDownload.Text = _locService.GetString("Settings_DownloadModel", "Download Model");
                btnDownload.Enabled = true;
                btnDownload.TabStop = true;
            }
        };

        Action updateModelCapabilities = () =>
        {
            string modelType = (cmbModel.SelectedItem as dynamic)?.Id ?? "light";
            lblModelCapabilities.Text = modelType switch
            {
                "alma" => _locService.GetString(
                    "Settings_ModelAlmaCapabilities",
                    "Validated offline targets: EN, RU, UK, DE, FR, ES."),
                "pro" => _locService.GetString(
                    "Settings_ModelQwenProCapabilities",
                    "Validated offline targets: EN, RU, UK, FR, ES."),
                _ => _locService.GetString(
                    "Settings_ModelLightCapabilities",
                    "Validated offline targets: EN, RU, FR, ES.")
            };
        };

        cmbModel.SelectedIndexChanged += (s, e) => {
            _currentSettings.OfflineModelType = (cmbModel.SelectedItem as dynamic)?.Id ?? "light";
            SaveSettings();
            updateDownloadButton();
            updateModelCapabilities();
        };
        
        updateDownloadButton();
        updateModelCapabilities();

        btnCancelDownload.Click += (_, _) =>
        {
            btnCancelDownload.Enabled = false;
            activeDownloadCancellation?.Cancel();
        };
        
        btnDownload.Click += async (s, e) =>
        {
            if (activeDownloadCancellation != null || selectedModelIsDownloaded)
                return;

            using var downloadCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                _lifetimeCancellation.Token);
            activeDownloadCancellation = downloadCancellation;
            btnDownload.Enabled = false;
            cmbModel.Enabled = false;
            lblModelCapabilities.Visible = false;
            progressDownload.Visible = true;
            progressDownload.Value = 0;
            btnCancelDownload.Enabled = true;
            btnCancelDownload.Visible = true;
            btnDownload.Text = _locService.GetString("Settings_Downloading", "Downloading...");
            try
            {
                string modelType = _currentSettings.OfflineModelType;
                var descriptor = OfflineModelCatalog.Get(modelType);
                string path = OfflineModelLocator.GetModelPath(modelType);

                await downloadService.DownloadModelAsync(descriptor, path, p =>
                {
                    if (downloadCancellation.IsCancellationRequested || progressDownload.IsDisposed)
                        return;

                    void UpdateProgress() => progressDownload.Value = Math.Clamp((int)(p * 100), 0, 100);
                    if (progressDownload.InvokeRequired)
                        progressDownload.BeginInvoke(UpdateProgress);
                    else
                        UpdateProgress();
                }, downloadCancellation.Token);
            }
            catch (OperationCanceledException) when (downloadCancellation.IsCancellationRequested)
            {
                if (!_lifetimeCancellation.IsCancellationRequested && !IsDisposed && !Disposing)
                    btnDownload.Text = _locService.GetString("Settings_DownloadCancelled", "Download cancelled");
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing) return;
                btnDownload.Text = _locService.GetString("Settings_DownloadError", "Download Error");
                MessageBox.Show(
                    this,
                    _locService.GetString("Settings_DownloadError", "Download Error") + ": " + ex.Message,
                    "LayoutFix",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                activeDownloadCancellation = null;
                if (!_lifetimeCancellation.IsCancellationRequested && !IsDisposed && !Disposing)
                {
                    cmbModel.Enabled = true;
                    lblModelCapabilities.Visible = true;
                    progressDownload.Visible = false;
                    btnCancelDownload.Visible = false;
                    updateDownloadButton();
                }
            }
        };

        var downloadRow = new TableLayoutPanel
        {
            Height = 40,
            MinimumSize = new Size(0, 40),
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            AccessibleName = "Translation.DownloadRow"
        };
        downloadRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        downloadRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        downloadRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        downloadRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        downloadRow.Controls.Add(btnDownload, 0, 0);
        downloadRow.Controls.Add(progressDownload, 1, 0);
        downloadRow.Controls.Add(btnCancelDownload, 2, 0);
        AddStackRow(stack, downloadRow, 2);
        AddStackRow(stack, lblModelCapabilities, 12);

        var locales = new LangItem[] {
            new LangItem{ Code="en", Name="English" }, new LangItem{ Code="ru", Name="Русский" }, new LangItem{ Code="uk", Name="Українська" },
            new LangItem{ Code="de", Name="Deutsch" }, new LangItem{ Code="pl", Name="Polski" }, new LangItem{ Code="es", Name="Español" },
            new LangItem{ Code="cs", Name="Čeština" }, new LangItem{ Code="fr", Name="Français" }, new LangItem{ Code="it", Name="Italiano" },
            new LangItem{ Code="tr", Name="Türkçe" }, new LangItem{ Code="kk", Name="Қазақ тілі" }, new LangItem{ Code="ka", Name="ქართული" },
            new LangItem{ Code="sr", Name="Српски" }, new LangItem{ Code="hy", Name="Հայերեն" }, new LangItem{ Code="he", Name="עברית" },
            new LangItem{ Code="ro", Name="Română" }, new LangItem{ Code="sk", Name="Slovenčina" }, new LangItem{ Code="nl", Name="Nederlands" },
            new LangItem{ Code="bg", Name="Български" }, new LangItem{ Code="el", Name="Ελληνικά" }, new LangItem{ Code="th", Name="ไทย" },
            new LangItem{ Code="pt", Name="Português" }
        };

        AddStackRow(stack, CreateLanguageDropdown(
            _locService.GetString("Settings_TranslateLang1", "Translate to Language 1"),
            _currentSettings.TranslateLang1,
            locales,
            v => { _currentSettings.TranslateLang1 = v; SaveSettings(); },
            "Translation.Language1"));
        AddStackRow(stack, CreateLanguageDropdown(
            _locService.GetString("Settings_TranslateLang2", "Translate to Language 2"),
            _currentSettings.TranslateLang2,
            locales,
            v => { _currentSettings.TranslateLang2 = v; SaveSettings(); },
            "Translation.Language2"));
        AddStackRow(stack, CreateLanguageDropdown(
            _locService.GetString("Settings_TranslateLang3", "Translate to Language 3"),
            _currentSettings.TranslateLang3,
            locales,
            v => { _currentSettings.TranslateLang3 = v; SaveSettings(); },
            "Translation.Language3"));

        AddStackRow(stack, CreateOnlineProviderSection(), 8);
        AddStackRow(stack, CreateGlossarySection(), 8);

        _tabTranslate.Controls.Add(viewport);
    }

    private Panel CreateOnlineProviderSection()
    {
        var panel = new Panel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 128),
            Margin = new Padding(0, 6, 0, 4),
            Padding = new Padding(0, 6, 0, 4),
            AccessibleName = "Translation.ProviderSection"
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var providerRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 6),
            Padding = Padding.Empty
        };

        var lblProvider = new Label
        {
            Text = _locService.GetString("Settings_OnlineProvider", "Online provider:"),
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 10F),
            AutoSize = true,
            Margin = new Padding(0, 7, 10, 4)
        };
        providerRow.Controls.Add(lblProvider);

        var providerButtons = new List<(string Id, Button Button)>();
        var txtEndpoint = new TextBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(8, 5, 8, 5),
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            Text = _currentSettings.CustomTranslationEndpoint,
            PlaceholderText = "http://127.0.0.1:11434/v1/chat/completions",
            AccessibleName = "Translation.CustomEndpoint"
        };
        var txtModel = new TextBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(8, 5, 8, 5),
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            Text = _currentSettings.CustomTranslationModel,
            PlaceholderText = "qwen2.5:3b",
            AccessibleName = "Translation.CustomModel"
        };

        var customRow = new TableLayoutPanel
        {
            Height = 38,
            MinimumSize = new Size(0, 38),
            ColumnCount = 5,
            RowCount = 1,
            Margin = new Padding(0, 2, 0, 0),
            Padding = Padding.Empty,
            AccessibleName = "Translation.CustomProviderRow"
        };
        customRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        customRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
        customRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        customRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
        customRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lblEndpoint = new Label
        {
            Text = _locService.GetString("Settings_CustomEndpoint", "Endpoint URL"),
            ForeColor = _textColor,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = Padding.Empty
        };
        var lblModel = new Label
        {
            Text = _locService.GetString("Settings_CustomModel", "Model name"),
            ForeColor = _textColor,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(4, 0, 0, 0)
        };
        var btnSaveCustom = new Button
        {
            Text = _locService.GetString("Settings_Save", "Save"),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(88, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            Padding = new Padding(10, 2, 10, 2),
            Margin = new Padding(4, 3, 0, 3),
            Anchor = AnchorStyles.None,
            AccessibleName = "Translation.SaveProviderConfig"
        };
        customRow.Controls.Add(lblEndpoint, 0, 0);
        customRow.Controls.Add(txtEndpoint, 1, 0);
        customRow.Controls.Add(lblModel, 2, 0);
        customRow.Controls.Add(txtModel, 3, 0);
        customRow.Controls.Add(btnSaveCustom, 4, 0);

        void RefreshProviderSelection()
        {
            var active = (_currentSettings.OnlineTranslationProvider ?? "google").ToLowerInvariant();
            foreach (var (id, button) in providerButtons)
            {
                var isSelected = string.Equals(id, active, StringComparison.OrdinalIgnoreCase);
                button.BackColor = isSelected ? _accentColor : _sidebarColor;
                button.ForeColor = isSelected ? Color.White : _textColor;
            }

            var needsEndpoint = active is "libretranslate" or "openai-compatible";
            var needsModel = active == "openai-compatible";
            txtEndpoint.Enabled = needsEndpoint;
            txtModel.Enabled = needsModel;
            txtEndpoint.PlaceholderText = active == "libretranslate"
                ? "http://127.0.0.1:5000/translate"
                : "http://127.0.0.1:11434/v1/chat/completions";
        }

        void AddProviderPill(string id, string labelKey, string fallbackLabel, string accessibleName)
        {
            var btn = new Button
            {
                Text = _locService.GetString(labelKey, fallbackLabel),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowOnly,
                MinimumSize = new Size(88, 30),
                FlatStyle = FlatStyle.Flat,
                Padding = new Padding(10, 2, 10, 2),
                Margin = new Padding(0, 2, 8, 2),
                AccessibleName = accessibleName
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 96);
            btn.Click += (_, _) =>
            {
                _currentSettings.OnlineTranslationProvider = id;
                SaveSettings();
                RefreshProviderSelection();
            };
            providerButtons.Add((id, btn));
            providerRow.Controls.Add(btn);
        }

        AddProviderPill("google", "Settings_ProviderGoogle", "Google", "Translation.Provider.Google");
        AddProviderPill("deepl", "Settings_ProviderDeepL", "DeepL", "Translation.Provider.DeepL");
        AddProviderPill("libretranslate", "Settings_ProviderLibreTranslate", "LibreTranslate", "Translation.Provider.LibreTranslate");
        AddProviderPill("openai-compatible", "Settings_ProviderOpenAi", "Ollama / OpenAI", "Translation.Provider.OpenAi");

        btnSaveCustom.Click += (_, _) =>
        {
            var rawEndpoint = txtEndpoint.Text.Trim();
            if (!string.IsNullOrEmpty(rawEndpoint) &&
                (!Uri.TryCreate(rawEndpoint, UriKind.Absolute, out var uri) ||
                 (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
            {
                MessageBox.Show(
                    this,
                    _locService.GetString("Settings_ProviderInvalidEndpoint", "Enter a valid HTTP or HTTPS endpoint URL."),
                    "LayoutFix",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            _currentSettings.CustomTranslationEndpoint = rawEndpoint;
            _currentSettings.CustomTranslationModel = txtModel.Text.Trim();
            SaveSettings();
        };

        RefreshProviderSelection();
        AddStackRow(stack, providerRow, 2);
        AddStackRow(stack, customRow, 0);
        panel.Controls.Add(stack);
        return panel;
    }

    private Panel CreateGlossarySection()
    {
        var panel = new Panel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 185),
            Margin = new Padding(0, 6, 0, 8),
            Padding = Padding.Empty,
            AccessibleName = "Translation.GlossarySection"
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var lblTitle = new Label
        {
            Text = _locService.GetString("Settings_GlossaryTitle", "Translation glossary (term → translation)"),
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6)
        };

        var addRow = new TableLayoutPanel
        {
            Height = 38,
            MinimumSize = new Size(0, 38),
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 6),
            Padding = Padding.Empty
        };
        addRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        addRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        addRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        addRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var txtSource = new TextBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 5, 8, 5),
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            PlaceholderText = _locService.GetString("Settings_GlossarySourcePlaceholder", "Source term"),
            AccessibleName = "Translation.GlossarySource"
        };
        var txtTarget = new TextBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 5, 8, 5),
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            PlaceholderText = _locService.GetString("Settings_GlossaryTargetPlaceholder", "Forced translation"),
            AccessibleName = "Translation.GlossaryTarget"
        };
        var btnAdd = new Button
        {
            Text = _locService.GetString("Settings_Add", "Add"),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(88, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = _accentColor,
            ForeColor = Color.White,
            Padding = new Padding(10, 2, 10, 2),
            Margin = new Padding(0, 3, 6, 3),
            AccessibleName = "Translation.GlossaryAdd"
        };
        btnAdd.FlatAppearance.BorderSize = 0;

        var btnRemove = new Button
        {
            Text = _locService.GetString("Settings_Remove", "Remove"),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(92, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            Padding = new Padding(10, 2, 10, 2),
            Margin = new Padding(0, 3, 0, 3),
            AccessibleName = "Translation.GlossaryRemove"
        };

        var lstGlossary = new ListBox
        {
            Dock = DockStyle.Fill,
            Height = 96,
            MinimumSize = new Size(0, 96),
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            BorderStyle = BorderStyle.FixedSingle,
            AccessibleName = "Translation.GlossaryList"
        };

        void RefreshGlossary()
        {
            lstGlossary.BeginUpdate();
            lstGlossary.Items.Clear();
            foreach (var pair in _currentSettings.TranslationGlossary.OrderBy(p => p.Key, StringComparer.CurrentCultureIgnoreCase))
                lstGlossary.Items.Add($"{pair.Key} → {pair.Value}");
            lstGlossary.EndUpdate();
        }

        btnAdd.Click += (_, _) =>
        {
            var source = txtSource.Text.Trim();
            var target = txtTarget.Text.Trim();
            if (source.Length == 0 || target.Length == 0)
                return;

            _currentSettings.TranslationGlossary[source] = target;
            txtSource.Clear();
            txtTarget.Clear();
            RefreshGlossary();
            SaveSettings();
        };

        btnRemove.Click += (_, _) =>
        {
            if (lstGlossary.SelectedItem is not string entry)
                return;

            var sep = entry.IndexOf(" → ", StringComparison.Ordinal);
            if (sep <= 0) return;
            var key = entry[..sep];
            if (_currentSettings.TranslationGlossary.Remove(key))
            {
                RefreshGlossary();
                SaveSettings();
            }
        };

        RefreshGlossary();
        addRow.Controls.Add(txtSource, 0, 0);
        addRow.Controls.Add(txtTarget, 1, 0);
        addRow.Controls.Add(btnAdd, 2, 0);
        addRow.Controls.Add(btnRemove, 3, 0);

        AddStackRow(stack, lblTitle, 2);
        AddStackRow(stack, addRow, 2);
        AddStackRow(stack, lstGlossary, 0);
        panel.Controls.Add(stack);
        return panel;
    }

    private TableLayoutPanel CreateLanguageDropdown(
        string label,
        string currentVal,
        LangItem[] locales,
        Action<string> onChange,
        string accessibleName)
    {
        var cmb = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 170,
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            DisplayMember = "Name",
            ValueMember = "Code",
            AccessibleName = accessibleName + ".Combo"
        };

        cmb.Items.AddRange(locales.Cast<object>().ToArray());
        var selectedIndex = Array.FindIndex(locales, locale =>
            string.Equals(locale.Code, currentVal, StringComparison.OrdinalIgnoreCase));
        cmb.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;
        cmb.SelectedIndexChanged += (s, e) =>
        {
            if (cmb.SelectedItem is LangItem item)
                onChange(item.Code);
        };
        
        return CreateControlSettingRow(label, cmb, accessibleName);
    }

    private void BuildAboutTab()
    {
        // Wrapped in an AutoScroll panel like the other tabs: this tab's
        // content is tall enough (logo, description, link, full diagnostics
        // report, copy button) that without scrolling the bottom controls
        // become unreachable whenever the window is short, at higher DPI, or
        // with larger Windows text scaling.
        var pnl = new Panel { Dock = DockStyle.Fill, AutoScroll = true };

        var lblTitle = new Label { Text = _locService.GetString("Settings_About", "About LayoutFix"), ForeColor = _textColor, Font = new Font("Segoe UI", 18, FontStyle.Bold), AutoSize = true, Location = new Point(0, 0) };
        var secondary = _textColor == Color.White ? Color.Silver : Color.FromArgb(65, 65, 65);

        var picLogo = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.Zoom,
            Width = 100, Height = 100,
            Location = new Point(0, 50)
        };
        
        string logoPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "logo.png");
        if (System.IO.File.Exists(logoPath))
        {
            picLogo.Image = Image.FromFile(logoPath);
        }
        else
        {
            picLogo.Image = this.Icon?.ToBitmap();
        }

        string version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.9";
        var lblDesc = new Label
        {
            Text = $"LayoutFix v{version}\n" +
                _locService.GetString("Settings_BuiltWith", "Built with .NET 8.") + "\n" +
                _locService.GetString("Settings_AboutTagline", "Automatic keyboard layout correction and translation."),
            ForeColor = secondary,
            Font = new Font("Segoe UI", 12),
            AutoSize = true,
            Location = new Point(120, 50)
        };
        MeasureNow(lblDesc);

        var linkGitHub = new LinkLabel
        {
            Text = _locService.GetString("Settings_ViewOnGitHub", "View on GitHub"),
            AutoSize = true,
            Font = new Font("Segoe UI", 10),
            LinkColor = _accentColor,
            ActiveLinkColor = _accentColor,
            VisitedLinkColor = _accentColor,
            Location = new Point(120, lblDesc.Bottom + 8)
        };
        MeasureNow(linkGitHub);
        const string repoUrl = "https://github.com/Wave-is/LayoutFix";
        linkGitHub.Links.Add(0, linkGitHub.Text.Length, repoUrl);
        linkGitHub.LinkClicked += (_, e) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = e.Link?.LinkData as string ?? repoUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception exception)
            {
                _logger.LogError("Failed to open the GitHub page", exception);
            }
        };

        Panel? updatePanel = null;
        if (_updateService != null)
        {
            var updateLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 2,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.Transparent
            };
            updateLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            updateLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            updateLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            updateLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            updateLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            updatePanel = updateLayout;
            updateLayout.AccessibleName = "About.Update";
            updateLayout.AutoSize = true;
            updateLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            updateLayout.Dock = DockStyle.None;

            var lblUpdateTitle = new Label
            {
                Text = _locService.GetString("Settings_Updates", "Updates"),
                AutoSize = true,
                ForeColor = _textColor,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty
            };
            var lblUpdateStatus = new Label
            {
                ForeColor = secondary,
                Font = new Font("Segoe UI", 9F),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                AccessibleName = "About.Update.Status"
            };
            var btnCheckUpdate = new Button
            {
                Text = _locService.GetString("Settings_CheckUpdates", "Check now"),
                Dock = DockStyle.Fill,
                Margin = new Padding(4),
                BackColor = _accentColor,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                AccessibleName = "About.Update.Check"
            };
            btnCheckUpdate.FlatAppearance.BorderSize = 0;
            btnCheckUpdate.AutoSize = true;
            btnCheckUpdate.Dock = DockStyle.None;
            btnCheckUpdate.Anchor = AnchorStyles.Left;
            btnCheckUpdate.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnCheckUpdate.Padding = new Padding(8, 2, 8, 2);
            var btnInstallUpdate = new Button
            {
                Text = _locService.GetString("Settings_RestartToUpdate", "Restart and update"),
                Dock = DockStyle.Fill,
                Margin = new Padding(4),
                BackColor = _accentColor,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                AccessibleName = "About.Update.Install",
                Visible = false
            };
            btnInstallUpdate.FlatAppearance.BorderSize = 0;
            btnInstallUpdate.AutoSize = true;
            btnInstallUpdate.Dock = DockStyle.None;
            btnInstallUpdate.Anchor = AnchorStyles.Left;
            btnInstallUpdate.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnInstallUpdate.Padding = btnCheckUpdate.Padding;

            string UpdateStatusText(AppUpdateState state) => state.Status switch
            {
                AppUpdateStatus.Checking => _locService.GetString(
                    "Settings_UpdateChecking", "Checking for updates…"),
                AppUpdateStatus.Downloading => string.Format(
                    _locService.GetString(
                        "Settings_UpdateDownloading",
                        "Downloading {0}: {1}%"),
                    state.Version,
                    state.ProgressPercent),
                AppUpdateStatus.ReadyToInstall => string.Format(
                    _locService.GetString(
                        "Settings_UpdateReady",
                        "Version {0} is ready to install."),
                    state.Version),
                AppUpdateStatus.Installing => _locService.GetString(
                    "Settings_UpdateInstalling", "Preparing to restart…"),
                AppUpdateStatus.UpToDate => _locService.GetString(
                    "Settings_UpdateCurrent", "You have the latest stable version."),
                AppUpdateStatus.Failed => _locService.GetString(
                    "Settings_UpdateFailed", "Update check failed. You can retry."),
                _ => _locService.GetString(
                    "Settings_UpdateIdle", "Stable updates are verified before installation.")
            };

            void RenderUpdateState(AppUpdateState state)
            {
                if (IsDisposed) return;
                lblUpdateStatus.Text = UpdateStatusText(state);
                var busy = state.Status is AppUpdateStatus.Checking or AppUpdateStatus.Downloading or
                    AppUpdateStatus.Installing;
                btnCheckUpdate.Enabled = !busy;
                btnInstallUpdate.Visible = state.Status == AppUpdateStatus.ReadyToInstall;
                btnInstallUpdate.Enabled = state.Status == AppUpdateStatus.ReadyToInstall;
            }

            EventHandler<AppUpdateState>? updateHandler = null;
            updateHandler = (_, state) =>
            {
                if (IsDisposed || Disposing) return;
                try
                {
                    if (InvokeRequired)
                        BeginInvoke(() => RenderUpdateState(state));
                    else
                        RenderUpdateState(state);
                }
                catch (InvalidOperationException)
                {
                }
            };
            _updateService.StateChanged += updateHandler;
            FormClosed += (_, _) => _updateService.StateChanged -= updateHandler;
            btnCheckUpdate.Click += async (_, _) =>
                await _updateService.CheckAndDownloadAsync(
                    force: true,
                    cancellationToken: _lifetimeCancellation.Token);
            btnInstallUpdate.Click += (_, _) =>
            {
                if (_updateService.TryStartInstaller())
                    Application.Exit();
            };

            updateLayout.Controls.Add(lblUpdateTitle, 0, 0);
            updateLayout.SetColumnSpan(lblUpdateTitle, 3);
            updateLayout.Controls.Add(lblUpdateStatus, 0, 1);
            updateLayout.Controls.Add(btnCheckUpdate, 1, 1);
            updateLayout.Controls.Add(btnInstallUpdate, 2, 1);
            RenderUpdateState(_updateService.State);
        }

        int diagnosticsY = Math.Max(
            picLogo.Bottom,
            updatePanel?.Bottom ?? linkGitHub.Bottom) + 20;
        var lblDiagnostics = new Label
        {
            Text = _locService.GetString("Settings_DiagnosticsReport", "Safe diagnostic report"),
            ForeColor = _textColor,
            Font = new Font("Segoe UI", 11, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(0, diagnosticsY)
        };
        MeasureNow(lblDiagnostics);
        var lblDiagnosticsPrivacy = new Label
        {
            Text = _locService.GetString(
                "Settings_DiagnosticsPrivacy",
                "Contains technical configuration counts only—no typed text, clipboard data, paths, API keys, or log contents."),
            ForeColor = secondary,
            Font = new Font("Segoe UI", 9),
            Location = new Point(0, lblDiagnostics.Bottom + 8),
            Width = 780,
            Height = 34
        };
        var txtDiagnostics = new TextBox
        {
            Text = DiagnosticsReportBuilder.Build(_currentSettings, version),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = _sidebarColor,
            ForeColor = _textColor,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 9),
            Location = new Point(0, lblDiagnosticsPrivacy.Bottom + 8),
            Width = 780,
            Height = 238,
            AccessibleName = "DiagnosticsReport.Preview"
        };
        var btnCopyDiagnostics = new Button
        {
            Text = _locService.GetString("Settings_CopyDiagnostics", "Copy report"),
            Location = new Point(0, txtDiagnostics.Bottom + 12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowOnly,
            MinimumSize = new Size(160, 30),
            Height = 30,
            BackColor = _accentColor,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            AccessibleName = "DiagnosticsReport.Copy"
        };
        btnCopyDiagnostics.FlatAppearance.BorderSize = 0;
        MeasureNow(btnCopyDiagnostics);
        var lblCopyStatus = new Label
        {
            ForeColor = Color.Gray,
            Font = new Font("Segoe UI", 9),
            AutoSize = true,
            Location = new Point(btnCopyDiagnostics.Right + 10, txtDiagnostics.Bottom + 19),
            AccessibleName = "DiagnosticsReport.Status"
        };
        btnCopyDiagnostics.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(txtDiagnostics.Text);
                lblCopyStatus.Text = _locService.GetString("Settings_DiagnosticsCopied", "Copied to clipboard.");
            }
            catch
            {
                lblCopyStatus.Text = _locService.GetString("Settings_DiagnosticsCopyError", "Clipboard is temporarily unavailable.");
            }
        };

        var content = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(0, 0, 12, 12) };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Row(Control c, int top, bool fill = true)
        {
            int row = content.RowCount++;
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            c.Margin = new Padding(0, top, 0, 0);
            c.Anchor = AnchorStyles.Top | AnchorStyles.Left | (fill ? AnchorStyles.Right : AnchorStyles.None);
            content.Controls.Add(c, 0, row);
        }
        Row(lblTitle, 0);
        var intro = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 2 };
        intro.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        intro.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        picLogo.Size = new Size(64, 64);
        picLogo.Margin = new Padding(0, 2, 12, 0);
        intro.Controls.Add(picLogo, 0, 0);
        intro.SetRowSpan(picLogo, 2);
        lblDesc.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        intro.Controls.Add(lblDesc, 1, 0);
        intro.Controls.Add(linkGitHub, 1, 1);
        Row(intro, 6);
        if (updatePanel != null) Row(updatePanel, 14);
        Row(lblDiagnostics, 14);
        lblDiagnosticsPrivacy.AutoSize = true;
        Row(lblDiagnosticsPrivacy, 4);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        actions.Controls.Add(btnCopyDiagnostics);
        actions.Controls.Add(lblCopyStatus);
        Row(actions, 6);
        txtDiagnostics.Height = 160;
        Row(txtDiagnostics, 5);
        pnl.Controls.Add(content);
        _tabAbout.Controls.Add(pnl);
    }

    [DllImport("user32.dll")]
    public static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);
    [DllImport("user32.dll")]
    public static extern bool ReleaseCapture();

    private void PnlTopBar_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 0x2, 0); // WM_NCLBUTTONDOWN
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var pen = new Pen(Color.FromArgb(50, 50, 50), 1))
        {
            e.Graphics.DrawRectangle(pen, 0, 0, this.Width - 1, this.Height - 1);
        }
    }
}
