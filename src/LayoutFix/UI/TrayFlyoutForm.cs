using System;
using System.Drawing;
using System.Windows.Forms;
using LayoutFix.Core.Interfaces;
using LayoutFix.Core.Services;
using LayoutFix.Services;
using LayoutFix.UI.Controls;

namespace LayoutFix.UI;

/// <summary>
/// Compact Windows 11 quick-control flyout shown on left-click of the tray icon.
/// </summary>
public sealed class TrayFlyoutForm : Form
{
    private readonly ISettingsService _settingsService;
    private readonly ILocalizationService _loc;
    private readonly SessionStatsService? _sessionStats;
    private readonly HookRecoveryCoordinator _hookRecovery;
    private readonly IAppUpdateService _updateService;
    private readonly Action _openTranslator;
    private readonly Action _openSettings;
    private readonly Action _onStateChanged;

    private string _activeProcessName = string.Empty;
    private bool _isDark = true;
    private Color _bgColor;
    private Color _cardColor;
    private Color _borderColor;
    private Color _textColor;
    private Color _mutedColor;
    private readonly Color _accentColor = Color.FromArgb(0, 120, 215);

    private Label _lblLayoutBadge = null!;
    private Label _lblHookStatus = null!;
    private Label _lblActiveApp = null!;
    private Button _btnAppAll = null!;
    private Button _btnAppManual = null!;
    private Button _btnAppDisabled = null!;
    private ToggleSwitch _swAutoConvert = null!;
    private Button _btnPause15 = null!;
    private Button _btnPause60 = null!;
    private Button _btnResume = null!;
    private Label _lblPauseStatus = null!;
    private Label _lblStatAuto = null!;
    private Label _lblStatManual = null!;
    private Label _lblStatTranslate = null!;
    private Button _btnUpdate = null!;
    private bool _updatingControls;

    public TrayFlyoutForm(
        ISettingsService settingsService,
        ILocalizationService loc,
        SessionStatsService? sessionStats,
        HookRecoveryCoordinator hookRecovery,
        IAppUpdateService updateService,
        Action openTranslator,
        Action openSettings,
        Action onStateChanged)
    {
        _settingsService = settingsService;
        _loc = loc;
        _sessionStats = sessionStats;
        _hookRecovery = hookRecovery;
        _updateService = updateService;
        _openTranslator = openTranslator;
        _openSettings = openSettings;
        _onStateChanged = onStateChanged;

        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Width = 336;
        Height = 368;
        Padding = new Padding(14);
        KeyPreview = true;
        AccessibleName = "TrayFlyout";

        BuildLayout();

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
                Hide();
        };
        Deactivate += (_, _) => Hide();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeManager.ApplyWindows11Chrome(this, _isDark);
    }

    public void ShowNearAnchor(Point anchor, string activeLayoutCode, string activeProcessName)
    {
        _activeProcessName = activeProcessName ?? string.Empty;
        ApplyThemePalette();
        RefreshContent(activeLayoutCode);

        var workArea = Screen.FromPoint(anchor).WorkingArea;
        var x = Math.Clamp(anchor.X - Width / 2, workArea.Left + 8, workArea.Right - Width - 8);
        var y = Math.Clamp(anchor.Y - Height - 12, workArea.Top + 8, workArea.Bottom - Height - 8);
        Location = new Point(x, y);

        if (!Visible)
            Show();
        Activate();
    }

    private void ApplyThemePalette()
    {
        _isDark = ThemeManager.IsDarkTheme(_settingsService.Current.AppTheme);
        _bgColor = _isDark ? Color.FromArgb(26, 28, 32) : Color.FromArgb(245, 246, 248);
        _cardColor = _isDark ? Color.FromArgb(36, 39, 44) : Color.White;
        _borderColor = _isDark ? Color.FromArgb(58, 61, 68) : Color.FromArgb(216, 220, 226);
        _textColor = _isDark ? Color.White : Color.FromArgb(24, 24, 27);
        _mutedColor = _isDark ? Color.FromArgb(165, 170, 180) : Color.FromArgb(100, 106, 115);

        BackColor = _bgColor;
        ForeColor = _textColor;
        ThemeManager.ApplyWindows11Chrome(this, _isDark);
    }

    private void BuildLayout()
    {
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // 1. Header
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lblTitle = new Label
        {
            Text = "LayoutFix",
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            AutoSize = true,
            Anchor = AnchorStyles.Left
        };
        _lblHookStatus = new Label
        {
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Color.Gray,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 2, 0, 0),
            AutoEllipsis = true
        };
        _lblLayoutBadge = new Label
        {
            Size = new Size(36, 24),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = _accentColor,
            TextAlign = ContentAlignment.MiddleCenter,
            Anchor = AnchorStyles.Right
        };
        header.Controls.Add(lblTitle, 0, 0);
        header.Controls.Add(_lblHookStatus, 1, 0);
        header.Controls.Add(_lblLayoutBadge, 2, 0);

        // 2. Active external app quick mode
        var appCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 8), Margin = new Padding(0, 4, 0, 4) };
        var appRoot = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent };
        appRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        appRoot.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        _lblActiveApp = new Label
        {
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            BackColor = Color.Transparent
        };
        var modeRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Color.Transparent };
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));

        _btnAppAll = CreateModeButton(_loc.GetString("Flyout_ModeAll", "All"), AppExclusionMode.AllAllowed);
        _btnAppManual = CreateModeButton(_loc.GetString("Flyout_ModeManual", "Manual"), AppExclusionMode.ManualOnly);
        _btnAppDisabled = CreateModeButton(_loc.GetString("Flyout_ModeOff", "Off"), AppExclusionMode.Disabled);
        modeRow.Controls.Add(_btnAppAll, 0, 0);
        modeRow.Controls.Add(_btnAppManual, 1, 0);
        modeRow.Controls.Add(_btnAppDisabled, 2, 0);
        appRoot.Controls.Add(_lblActiveApp, 0, 0);
        appRoot.Controls.Add(modeRow, 0, 1);
        appCard.Controls.Add(appRoot);

        // 3. Auto-correction toggle + temporary pause
        var autoCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 8), Margin = new Padding(0, 4, 0, 4) };
        var autoRoot = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent };
        autoRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        autoRoot.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var autoToggleRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent };
        autoToggleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        autoToggleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
        var lblAuto = new Label
        {
            Text = _loc.GetString("Tray_AutomaticCorrection", "Automatic correction"),
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            BackColor = Color.Transparent
        };
        _swAutoConvert = new ToggleSwitch { Anchor = AnchorStyles.Right };
        _swAutoConvert.CheckedChanged += (_, _) =>
        {
            if (_updatingControls) return;
            _settingsService.Current.AutoConversionEnabled = _swAutoConvert.Checked;
            if (_swAutoConvert.Checked)
                _sessionStats?.Resume();
            _settingsService.Save(_settingsService.Current);
            _onStateChanged();
            RefreshContent(_lblLayoutBadge.Text);
        };
        autoToggleRow.Controls.Add(lblAuto, 0, 0);
        autoToggleRow.Controls.Add(_swAutoConvert, 1, 0);

        var pauseRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, BackColor = Color.Transparent };
        pauseRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        pauseRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pauseRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pauseRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _lblPauseStatus = new Label
        {
            Font = new Font("Segoe UI", 8.5F),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            BackColor = Color.Transparent
        };
        _btnPause15 = CreateCompactButton(_loc.GetString("Flyout_Pause15", "15m"), () => PauseAndRefresh(TimeSpan.FromMinutes(15)));
        _btnPause60 = CreateCompactButton(_loc.GetString("Flyout_Pause60", "1h"), () => PauseAndRefresh(TimeSpan.FromHours(1)));
        _btnResume = CreateCompactButton(_loc.GetString("Flyout_Resume", "Resume"), () =>
        {
            _sessionStats?.Resume();
            _onStateChanged();
            RefreshContent(_lblLayoutBadge.Text);
        });
        pauseRow.Controls.Add(_lblPauseStatus, 0, 0);
        pauseRow.Controls.Add(_btnPause15, 1, 0);
        pauseRow.Controls.Add(_btnPause60, 2, 0);
        pauseRow.Controls.Add(_btnResume, 3, 0);

        autoRoot.Controls.Add(autoToggleRow, 0, 0);
        autoRoot.Controls.Add(pauseRow, 0, 1);
        autoCard.Controls.Add(autoRoot);

        // 4. Session stats (counts only, zero text)
        var statsCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 6), Margin = new Padding(0, 4, 0, 4) };
        var statsGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Color.Transparent };
        statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));

        _lblStatAuto = CreateStatLabel();
        _lblStatManual = CreateStatLabel();
        _lblStatTranslate = CreateStatLabel();
        statsGrid.Controls.Add(_lblStatAuto, 0, 0);
        statsGrid.Controls.Add(_lblStatManual, 1, 0);
        statsGrid.Controls.Add(_lblStatTranslate, 2, 0);
        statsCard.Controls.Add(statsGrid);

        // 5. Footer actions
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 6, 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));

        var btnTranslator = CreateFooterButton(_loc.GetString("Flyout_Translator", "Translator"), () =>
        {
            Hide();
            _openTranslator();
        });
        var btnSettings = CreateFooterButton(_loc.GetString("Flyout_Settings", "Settings"), () =>
        {
            Hide();
            _openSettings();
        });
        _btnUpdate = CreateFooterButton(_loc.GetString("Flyout_Update", "Updates"), () =>
        {
            if (_updateService.State.Status == AppUpdateStatus.ReadyToInstall)
            {
                if (_updateService.TryStartInstaller())
                    Application.Exit();
                return;
            }
            _ = _updateService.CheckAndDownloadAsync(force: true);
            Hide();
        });
        footer.Controls.Add(btnTranslator, 0, 0);
        footer.Controls.Add(btnSettings, 1, 0);
        footer.Controls.Add(_btnUpdate, 2, 0);

        stack.Controls.Add(header, 0, 0);
        stack.Controls.Add(appCard, 0, 1);
        stack.Controls.Add(autoCard, 0, 2);
        stack.Controls.Add(statsCard, 0, 3);
        stack.Controls.Add(footer, 0, 4);
        Controls.Add(stack);
    }

    private void PauseAndRefresh(TimeSpan duration)
    {
        _sessionStats?.PauseFor(duration);
        _onStateChanged();
        RefreshContent(_lblLayoutBadge.Text);
    }

    private Button CreateModeButton(string text, AppExclusionMode mode)
    {
        var btn = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            Margin = new Padding(2),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.Click += (_, _) =>
        {
            if (string.IsNullOrEmpty(_activeProcessName))
                return;
            if (AppExclusionPolicy.SetMode(_settingsService.Current, _activeProcessName, mode))
                _settingsService.Save(_settingsService.Current);
            RefreshContent(_lblLayoutBadge.Text);
        };
        return btn;
    }

    private Button CreateCompactButton(string text, Action onClick)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(44, 24),
            Height = 24,
            Margin = new Padding(4, 2, 0, 2),
            Padding = new Padding(6, 0, 6, 0),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.5F),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private Button CreateFooterButton(string text, Action onClick)
    {
        var btn = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Margin = new Padding(3, 0, 3, 0),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Label CreateStatLabel() => new()
    {
        Font = new Font("Segoe UI", 9F),
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        BackColor = Color.Transparent
    };

    private void RefreshContent(string activeLayoutCode)
    {
        _updatingControls = true;
        try
        {
            var code = CaretIndicatorForm.NormalizeDisplayCode(activeLayoutCode);
            _lblLayoutBadge.Text = code.Length == 0 ? "EN" : code;

            _lblHookStatus.Text = _hookRecovery.IsOperational
                ? _loc.GetString("Flyout_HooksReady", "Hooks active")
                : _loc.GetString("Flyout_HooksReconnecting", "Reconnecting…");
            _lblHookStatus.ForeColor = _hookRecovery.IsOperational ? _mutedColor : Color.OrangeRed;

            var hasApp = !string.IsNullOrWhiteSpace(_activeProcessName);
            _lblActiveApp.Text = hasApp
                ? string.Format(_loc.GetString("Tray_ActiveAppFormat", "Active app: {0}"), _activeProcessName)
                : _loc.GetString("Flyout_NoActiveApp", "Active app: none");
            var mode = hasApp
                ? AppExclusionPolicy.GetMode(_settingsService.Current, _activeProcessName)
                : AppExclusionMode.AllAllowed;

            StyleModeButton(_btnAppAll, hasApp && mode == AppExclusionMode.AllAllowed, hasApp);
            StyleModeButton(_btnAppManual, hasApp && mode == AppExclusionMode.ManualOnly, hasApp);
            StyleModeButton(_btnAppDisabled, hasApp && mode == AppExclusionMode.Disabled, hasApp);

            _swAutoConvert.Checked = _settingsService.Current.AutoConversionEnabled;
            _swAutoConvert.BackColor = _cardColor;

            var paused = _sessionStats?.IsAutoCorrectionPaused == true;
            var remaining = _sessionStats?.RemainingPause;
            _lblPauseStatus.Text = paused && remaining.HasValue
                ? string.Format(_loc.GetString("Flyout_PausedFormat", "Paused ({0}m left)"), Math.Max(1, (int)Math.Ceiling(remaining.Value.TotalMinutes)))
                : _loc.GetString("Flyout_PauseLabel", "Quick pause:");
            _lblPauseStatus.ForeColor = paused ? Color.Orange : _mutedColor;
            _btnPause15.Visible = _settingsService.Current.AutoConversionEnabled && !paused;
            _btnPause60.Visible = _settingsService.Current.AutoConversionEnabled && !paused;
            _btnResume.Visible = paused;

            StyleSecondaryButton(_btnPause15);
            StyleSecondaryButton(_btnPause60);
            StyleSecondaryButton(_btnResume);

            _lblStatAuto.Text = string.Format(_loc.GetString("Flyout_StatAuto", "Auto\n{0}"), _sessionStats?.AutoCorrectionsCount ?? 0);
            _lblStatManual.Text = string.Format(_loc.GetString("Flyout_StatManual", "Manual\n{0}"), _sessionStats?.ManualCorrectionsCount ?? 0);
            _lblStatTranslate.Text = string.Format(_loc.GetString("Flyout_StatTranslated", "Translated\n{0}"), _sessionStats?.TranslationsCount ?? 0);
            _lblStatAuto.ForeColor = _textColor;
            _lblStatManual.ForeColor = _textColor;
            _lblStatTranslate.ForeColor = _textColor;

            _btnUpdate.Text = _updateService.State.Status == AppUpdateStatus.ReadyToInstall
                ? _loc.GetString("Flyout_RestartUpdate", "Install update")
                : _loc.GetString("Flyout_Update", "Updates");

            UpdateCardTheme(this);
        }
        finally
        {
            _updatingControls = false;
        }
    }

    private void StyleModeButton(Button button, bool active, bool enabled)
    {
        button.Enabled = enabled;
        button.BackColor = active ? _accentColor : (_isDark ? Color.FromArgb(48, 52, 58) : Color.FromArgb(232, 235, 240));
        button.ForeColor = active ? Color.White : _textColor;
    }

    private void StyleSecondaryButton(Button button)
    {
        button.BackColor = _isDark ? Color.FromArgb(50, 54, 60) : Color.FromArgb(230, 234, 240);
        button.ForeColor = _textColor;
    }

    private void UpdateCardTheme(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c is CardPanel card)
            {
                card.CardBackColor = _cardColor;
                card.CardBorderColor = _borderColor;
                card.Invalidate();
            }
            else if (c is Button btn && btn != _btnAppAll && btn != _btnAppManual && btn != _btnAppDisabled && btn != _btnPause15 && btn != _btnPause60 && btn != _btnResume)
            {
                StyleSecondaryButton(btn);
            }
            else if (c is Label lbl && lbl != _lblLayoutBadge && lbl != _lblHookStatus && lbl != _lblPauseStatus)
            {
                lbl.ForeColor = _textColor;
            }

            if (c.HasChildren)
                UpdateCardTheme(c);
        }
    }
}
