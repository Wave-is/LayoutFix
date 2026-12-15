using System;
using System.Drawing;
using System.Windows.Forms;
using LayoutFix.Core.Interfaces;
using LayoutFix.UI.Controls;

namespace LayoutFix.UI;

/// <summary>
/// Non-modal 3-step first-run onboarding wizard introducing privacy defaults,
/// interactive layout testing, and opt-in productivity toggles.
/// </summary>
public sealed class OnboardingForm : Form
{
    private readonly ISettingsService _settingsService;
    private readonly IAutoStartService _autoStartService;
    private readonly ILocalizationService _loc;
    private readonly ILayoutConverter? _layoutConverter;
    private readonly IKeyboardLayoutManager? _layoutManager;

    private readonly Color _accent = Color.FromArgb(0, 120, 215);
    private bool _isDark;
    private int _stepIndex;

    private Panel[] _pages = [];
    private Label _lblStep = null!;
    private Button _btnBack = null!;
    private Button _btnNext = null!;
    private TextBox _txtSandbox = null!;
    private Label _lblSandboxStatus = null!;
    private ToggleSwitch _swAutoConv = null!;
    private ToggleSwitch _swCaretPill = null!;
    private ToggleSwitch _swUndoHud = null!;
    private ToggleSwitch _swAutoStart = null!;

    public OnboardingForm(
        ISettingsService settingsService,
        IAutoStartService autoStartService,
        ILocalizationService loc,
        ILayoutConverter? layoutConverter = null,
        IKeyboardLayoutManager? layoutManager = null)
    {
        _settingsService = settingsService;
        _autoStartService = autoStartService;
        _loc = loc;
        _layoutConverter = layoutConverter;
        _layoutManager = layoutManager;
        _isDark = ThemeManager.IsDarkTheme(_settingsService.Current.AppTheme);

        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Text = _loc.GetString("Onboarding_Title", "Welcome to LayoutFix");
        Size = new Size(560, 440);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = _isDark ? Color.FromArgb(28, 28, 30) : Color.FromArgb(245, 246, 248);
        ForeColor = _isDark ? Color.White : Color.FromArgb(24, 24, 27);
        AccessibleName = "OnboardingWindow";

        BuildUi();
        ShowStep(0);

        FormClosing += (_, _) => MarkCompletedAndSave(applyToggles: false);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeManager.ApplyWindows11Chrome(this, _isDark, enableMica: true);
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(24, 18, 24, 18),
            BackColor = Color.Transparent
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        _lblStep = new Label
        {
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = _accent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        _pages = [BuildWelcomePage(), BuildSandboxPage(), BuildPreferencesPage()];
        foreach (var page in _pages)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            contentHost.Controls.Add(page);
        }

        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1 };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var btnSkip = CreateNavButton(_loc.GetString("Onboarding_Skip", "Skip"), primary: false);
        btnSkip.Click += (_, _) =>
        {
            MarkCompletedAndSave(applyToggles: false);
            Close();
        };

        _btnBack = CreateNavButton(_loc.GetString("Onboarding_Back", "Back"), primary: false);
        _btnBack.Click += (_, _) => ShowStep(_stepIndex - 1);

        _btnNext = CreateNavButton(_loc.GetString("Onboarding_Next", "Next"), primary: true);
        _btnNext.Click += (_, _) =>
        {
            if (_stepIndex < _pages.Length - 1)
            {
                ShowStep(_stepIndex + 1);
                return;
            }
            MarkCompletedAndSave(applyToggles: true);
            Close();
        };

        footer.Controls.Add(btnSkip, 0, 0);
        footer.Controls.Add(_btnBack, 2, 0);
        footer.Controls.Add(_btnNext, 3, 0);

        root.Controls.Add(_lblStep, 0, 0);
        root.Controls.Add(contentHost, 0, 1);
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
    }

    private Panel BuildWelcomePage()
    {
        var panel = new Panel { BackColor = Color.Transparent };
        var title = CreateHeaderLabel(_loc.GetString("Onboarding_WelcomeHeading", "Type smoothly across every keyboard layout"));
        var body = new Label
        {
            Text = _loc.GetString(
                "Onboarding_WelcomeBody",
                "LayoutFix works locally on your PC to fix text typed in the wrong keyboard layout, reverse accidental Caps Lock, change case, transliterate, and translate text on demand.\n\n• 100% private: typed text and clipboard contents are never logged.\n• Safe defaults: automatic replacement stays disabled in terminals, IDEs, and password fields.\n• Manual hotkeys like Scroll Lock, Pause, or Ctrl+` work anytime."),
            Font = new Font("Segoe UI", 10.5F),
            ForeColor = ForeColor,
            Location = new Point(0, 52),
            Size = new Size(495, 220)
        };
        panel.Controls.Add(title);
        panel.Controls.Add(body);
        return panel;
    }

    private Panel BuildSandboxPage()
    {
        var panel = new Panel { BackColor = Color.Transparent };
        var title = CreateHeaderLabel(_loc.GetString("Onboarding_SandboxHeading", "Try fixing wrong-layout text"));
        var desc = new Label
        {
            Text = _loc.GetString(
                "Onboarding_SandboxBody",
                "Below is a typical phrase typed on the English layout instead of Russian. Click Convert (or press Scroll Lock while focused in the field) to see instant correction:"),
            Font = new Font("Segoe UI", 10F),
            ForeColor = ForeColor,
            Location = new Point(0, 50),
            Size = new Size(495, 52)
        };

        _txtSandbox = new TextBox
        {
            Text = "ghbdtn",
            Font = new Font("Segoe UI", 14F),
            Location = new Point(0, 114),
            Size = new Size(340, 34),
            BackColor = _isDark ? Color.FromArgb(38, 40, 46) : Color.White,
            ForeColor = ForeColor,
            BorderStyle = BorderStyle.FixedSingle,
            AccessibleName = "Onboarding.Sandbox"
        };

        var btnTestConvert = CreateNavButton(_loc.GetString("Onboarding_TryConvert", "Convert"), primary: true);
        btnTestConvert.Location = new Point(352, 114);
        btnTestConvert.Size = new Size(135, 34);
        btnTestConvert.Click += (_, _) =>
        {
            if (_layoutConverter != null && _layoutManager != null)
            {
                var (converted, _, _) = _layoutConverter.AutoConvert(
                    _txtSandbox.Text,
                    _layoutManager.GetLayoutOrder());
                if (!string.IsNullOrEmpty(converted))
                {
                    _txtSandbox.Text = converted;
                    _lblSandboxStatus.Text = _loc.GetString("Onboarding_SandboxDone", "Converted! Try Ctrl+Shift+` or Scroll Lock on selected text anytime.");
                    return;
                }
            }
            if (string.Equals(_txtSandbox.Text.Trim(), "ghbdtn", StringComparison.OrdinalIgnoreCase))
            {
                _txtSandbox.Text = "привет";
                _lblSandboxStatus.Text = _loc.GetString("Onboarding_SandboxDone", "Converted! Try Ctrl+Shift+` or Scroll Lock on selected text anytime.");
            }
        };

        _lblSandboxStatus = new Label
        {
            Font = new Font("Segoe UI", 9.5F),
            ForeColor = _accent,
            Location = new Point(0, 162),
            Size = new Size(495, 48)
        };

        panel.Controls.Add(title);
        panel.Controls.Add(desc);
        panel.Controls.Add(_txtSandbox);
        panel.Controls.Add(btnTestConvert);
        panel.Controls.Add(_lblSandboxStatus);
        return panel;
    }

    private Panel BuildPreferencesPage()
    {
        var panel = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Color.Transparent
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var heading = CreateHeaderLabel(_loc.GetString("Onboarding_PrefsHeading", "Choose your comfort settings"));
        heading.Dock = DockStyle.Fill;
        panel.Controls.Add(heading, 0, 0);

        _swAutoConv = new ToggleSwitch { Checked = _settingsService.Current.AutoConversionEnabled };
        _swCaretPill = new ToggleSwitch { Checked = _settingsService.Current.CaretIndicatorEnabled };
        _swUndoHud = new ToggleSwitch { Checked = _settingsService.Current.AutoCorrectionUndoHudEnabled };
        _swAutoStart = new ToggleSwitch { Checked = _settingsService.Current.AutoStart };

        panel.Controls.Add(CreateOptionRow(_loc.GetString("Settings_AutoConv", "Enable automatic correction while typing"), _swAutoConv), 0, 1);
        panel.Controls.Add(CreateOptionRow(_loc.GetString("Settings_CaretIndicator", "Show floating language pill near cursor"), _swCaretPill), 0, 2);
        panel.Controls.Add(CreateOptionRow(_loc.GetString("Settings_UndoHud", "Show quick Undo mini-bar after auto-correction"), _swUndoHud), 0, 3);
        panel.Controls.Add(CreateOptionRow(_loc.GetString("Settings_AutoStart", "Start with Windows"), _swAutoStart), 0, 4);
        return panel;
    }

    private Control CreateOptionRow(string labelText, ToggleSwitch sw)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
        var lbl = new Label
        {
            Text = labelText,
            Font = new Font("Segoe UI", 10F),
            ForeColor = ForeColor,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        sw.Anchor = AnchorStyles.Right;
        sw.BackColor = BackColor;
        row.Controls.Add(lbl, 0, 0);
        row.Controls.Add(sw, 1, 0);
        return row;
    }

    private Label CreateHeaderLabel(string text) => new()
    {
        Text = text,
        Font = new Font("Segoe UI", 14F, FontStyle.Bold),
        ForeColor = ForeColor,
        Location = new Point(0, 6),
        Size = new Size(495, 36)
    };

    private Button CreateNavButton(string text, bool primary)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(88, 32),
            Height = 32,
            Margin = new Padding(6, 4, 0, 4),
            Padding = new Padding(10, 0, 10, 0),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, primary ? FontStyle.Bold : FontStyle.Regular),
            BackColor = primary ? _accent : (_isDark ? Color.FromArgb(48, 50, 56) : Color.FromArgb(228, 232, 238)),
            ForeColor = primary ? Color.White : ForeColor,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }

    private void ShowStep(int index)
    {
        _stepIndex = Math.Clamp(index, 0, _pages.Length - 1);
        for (var i = 0; i < _pages.Length; i++)
            _pages[i].Visible = i == _stepIndex;

        _lblStep.Text = string.Format(_loc.GetString("Onboarding_StepFormat", "Step {0} of {1}"), _stepIndex + 1, _pages.Length);
        _btnBack.Visible = _stepIndex > 0;
        _btnNext.Text = _stepIndex == _pages.Length - 1
            ? _loc.GetString("Onboarding_Finish", "Finish")
            : _loc.GetString("Onboarding_Next", "Next");
    }

    private void MarkCompletedAndSave(bool applyToggles)
    {
        if (applyToggles)
        {
            _settingsService.Current.AutoConversionEnabled = _swAutoConv.Checked;
            _settingsService.Current.CaretIndicatorEnabled = _swCaretPill.Checked;
            _settingsService.Current.AutoCorrectionUndoHudEnabled = _swUndoHud.Checked;
            _settingsService.Current.AutoStart = _swAutoStart.Checked;
            try { _autoStartService.IsAutoStartEnabled = _swAutoStart.Checked; } catch { }
        }

        if (_settingsService.Current.OnboardingCompleted && !applyToggles)
            return;

        _settingsService.Current.OnboardingCompleted = true;
        try { _settingsService.Save(_settingsService.Current); } catch { }
    }
}
