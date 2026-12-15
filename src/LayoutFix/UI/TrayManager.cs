using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using LayoutFix.Core.Interfaces;
using LayoutFix.Core.Services;
using LayoutFix.Infrastructure.Native;
using LayoutFix.Infrastructure.Services;
using LayoutFix.Services;
using LayoutFix.UI.Controls;

namespace LayoutFix.UI;

public class TrayManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ISettingsService _settingsService;
    private readonly IHotkeyCoordinator _hotkeyCoordinator;
    private readonly SettingsWindowProvider _settingsWindowProvider;
    private readonly ITranslatorWindowProvider _translatorWindowProvider;
    private readonly IAppUpdateService _updateService;
    private readonly HookRecoveryCoordinator _hookRecoveryCoordinator;
    private readonly ILocalizationService _locService;
    private readonly IActiveWindowProvider? _activeWindowProvider;
    private readonly PerAppLayoutService? _perAppLayoutService;
    private readonly IProfileSyncService? _profileSyncService;
    private readonly SessionStatsService? _sessionStats;
    private readonly SynchronizationContext _uiContext;
    private readonly System.Windows.Forms.Timer _layoutTimer;
    private CaretIndicatorForm? _caretIndicator;
    private TrayFlyoutForm? _flyout;
    private string _lastLayout = string.Empty;
    private string _lastExternalProcessName = string.Empty;
    private bool _hasObservedInitialLayout;
    private bool _lastUseFlagIcons = true;
    private bool _lastEnabled = true;
    private bool _lastPaused;
    private ToolStripMenuItem? _autoCorrectionMenuItem;
    private ToolStripMenuItem? _pause15MenuItem;
    private ToolStripMenuItem? _pause60MenuItem;
    private ToolStripMenuItem? _resumeMenuItem;
    private ToolStripMenuItem? _activeAppMenuItem;
    private ToolStripMenuItem? _appModeAllMenuItem;
    private ToolStripMenuItem? _appModeManualMenuItem;
    private ToolStripMenuItem? _appModeDisabledMenuItem;
    private ToolStripMenuItem? _hookStatusMenuItem;
    private ToolStripMenuItem? _updateMenuItem;
    private bool _updatingMenuState;
    private bool _disposed;

    public TrayManager(
        ISettingsService settingsService,
        IHotkeyCoordinator hotkeyCoordinator,
        SettingsWindowProvider settingsWindowProvider,
        ITranslatorWindowProvider translatorWindowProvider,
        IAppUpdateService updateService,
        HookRecoveryCoordinator hookRecoveryCoordinator,
        ILocalizationService locService,
        IActiveWindowProvider? activeWindowProvider = null,
        PerAppLayoutService? perAppLayoutService = null,
        IProfileSyncService? profileSyncService = null,
        SessionStatsService? sessionStats = null)
    {
        _settingsService = settingsService;
        _lastUseFlagIcons = _settingsService.Current.UseFlagIcons;
        _lastEnabled = _settingsService.Current.AutoConversionEnabled;
        _hotkeyCoordinator = hotkeyCoordinator;
        _settingsWindowProvider = settingsWindowProvider;
        _translatorWindowProvider = translatorWindowProvider;
        _updateService = updateService;
        _hookRecoveryCoordinator = hookRecoveryCoordinator;
        _locService = locService;
        _activeWindowProvider = activeWindowProvider;
        _perAppLayoutService = perAppLayoutService;
        _profileSyncService = profileSyncService;
        _sessionStats = sessionStats;
        _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

        RunStartupFolderSync();

        _notifyIcon = new NotifyIcon
        {
            Text = "LayoutFix",
            Visible = true,
            ContextMenuStrip = CreateContextMenu()
        };

        _notifyIcon.MouseClick += NotifyIcon_MouseClick;
        _notifyIcon.DoubleClick += (_, _) => ShowSettings();

        _layoutTimer = new System.Windows.Forms.Timer { Interval = 300 };
        _layoutTimer.Tick += LayoutTimer_Tick;
        _layoutTimer.Start();

        _hookRecoveryCoordinator.OperationalStateChanged += HookRecovery_OperationalStateChanged;
        _updateService.StateChanged += UpdateService_StateChanged;
        UpdateHookStatusMenuItem();
        UpdateUpdateMenuItem(_updateService.State);
        UpdateTrayIcon();
    }

    private void NotifyIcon_MouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            ToggleFlyout();
        }
    }

    private void ToggleFlyout()
    {
        if (_disposed)
            return;

        if (_flyout is { IsDisposed: false, Visible: true })
        {
            _flyout.Hide();
            return;
        }

        if (_flyout == null || _flyout.IsDisposed)
        {
            _flyout = new TrayFlyoutForm(
                _settingsService,
                _locService,
                _sessionStats,
                _hookRecoveryCoordinator,
                _updateService,
                OpenTranslator,
                ShowSettings,
                UpdateTrayIcon);
        }

        _flyout.ShowNearAnchor(Cursor.Position, _lastLayout, _lastExternalProcessName);
    }

    private void ShowSettings()
    {
        _settingsWindowProvider.Show();
    }

    private void LayoutTimer_Tick(object? sender, EventArgs e)
    {
        string currentLayout = GetActiveLayout();
        string? currentProcess = null;
        try
        {
            currentProcess = _activeWindowProvider?.GetActiveProcessName();
        }
        catch
        {
            currentProcess = null;
        }

        if (!AppExclusionPolicy.IsSystemOrSelfProcess(currentProcess))
        {
            var canonical = AppExclusionPolicy.FormatCanonicalProcessName(currentProcess);
            if (canonical.Length > 0)
                _lastExternalProcessName = canonical;

            _perAppLayoutService?.OnPoll(
                currentProcess,
                currentLayout,
                _settingsService.Current.RememberLayoutPerApp,
                code => _activeWindowProvider?.TrySwitchToLayout(code) == true);
        }

        bool currentUseFlags = _settingsService.Current.UseFlagIcons;
        bool currentEnabled = _settingsService.Current.AutoConversionEnabled;
        bool currentPaused = _sessionStats?.IsAutoCorrectionPaused == true;
        var layoutChanged = currentLayout != _lastLayout;

        if (layoutChanged || currentUseFlags != _lastUseFlagIcons || currentEnabled != _lastEnabled || currentPaused != _lastPaused)
        {
            _lastLayout = currentLayout;
            _lastUseFlagIcons = currentUseFlags;
            _lastEnabled = currentEnabled;
            _lastPaused = currentPaused;
            if (_autoCorrectionMenuItem != null)
            {
                _updatingMenuState = true;
                _autoCorrectionMenuItem.Checked = currentEnabled && !currentPaused;
                _updatingMenuState = false;
            }
            UpdateTrayIcon();

            if (layoutChanged && _hasObservedInitialLayout && _settingsService.Current.CaretIndicatorEnabled)
            {
                _caretIndicator ??= new CaretIndicatorForm();
                _caretIndicator.ShowLanguage(currentLayout, _settingsService.Current.AppTheme);
            }
            _hasObservedInitialLayout = true;
        }
    }

    private string GetActiveLayout()
    {
        try
        {
            return Win32.GetActiveLayoutCode();
        }
        catch
        {
            return "??";
        }
    }

    private void UpdateTrayIcon()
    {
        int size = SystemInformation.SmallIconSize.Width;
        if (size < 16) size = 16;
        bool isEnabled = _settingsService.Current.AutoConversionEnabled &&
            _sessionStats?.IsAutoCorrectionPaused != true;
        var hooksOperational = _hookRecoveryCoordinator.IsOperational;
        using var bitmap = RenderTrayIconBitmap(
            _lastLayout,
            _settingsService.Current.UseFlagIcons,
            isEnabled,
            hooksOperational,
            size);

        var iconHandle = bitmap.GetHicon();
        Icon newIcon;
        try
        {
            using var temporaryIcon = Icon.FromHandle(iconHandle);
            newIcon = (Icon)temporaryIcon.Clone();
        }
        finally
        {
            Win32.DestroyIcon(iconHandle);
        }

        var oldIcon = _notifyIcon.Icon;
        _notifyIcon.Icon = newIcon;
        var isPaused = _sessionStats?.IsAutoCorrectionPaused == true;
        var tooltip = !hooksOperational
            ? _locService.GetString("Tray_TooltipReconnecting", "LayoutFix — reconnecting input hooks")
            : isPaused
                ? _locService.GetString("Tray_TooltipPaused", "LayoutFix — automatic correction paused")
                : isEnabled
                    ? _locService.GetString("Tray_TooltipAutoOn", "LayoutFix — automatic correction on")
                    : _locService.GetString("Tray_TooltipManual", "LayoutFix — manual correction active");
        // NotifyIcon.Text has a hard 63-character limit and throws if exceeded.
        _notifyIcon.Text = tooltip.Length > 63 ? tooltip.Substring(0, 63) : tooltip;
        oldIcon?.Dispose();
    }

    internal static Bitmap RenderTrayIconBitmap(
        string? layout,
        bool useFlagIcons,
        bool automaticCorrectionEnabled,
        bool hooksOperational,
        int size)
    {
        size = Math.Clamp(size, 16, 64);
        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;

        var text = string.IsNullOrWhiteSpace(layout) ? "EN" : layout.Trim();
        if (text.Length > 2) text = text[..2];
        text = text.ToUpperInvariant();

        // The body itself carries the operating state, so the icon remains
        // readable at 16-24 px without the old square outline around "RU".
        var stateColor = hooksOperational
            ? (automaticCorrectionEnabled ? Color.FromArgb(232, 138, 0) : Color.FromArgb(0, 120, 215))
            : Color.FromArgb(205, 45, 58);
        var inset = Math.Max(1F, size * 0.06F);
        var body = new RectangleF(inset, inset, size - (2F * inset), size - (2F * inset));
        using var bodyPath = CreateRoundedIconPath(body, Math.Max(3F, size * 0.24F));

        if (useFlagIcons)
        {
            var savedState = graphics.Save();
            graphics.SetClip(bodyPath);
            DrawFlag(graphics, text, size);
            graphics.Restore(savedState);

            using var statePen = new Pen(stateColor, Math.Max(1.5F, size * 0.09F));
            graphics.DrawPath(statePen, bodyPath);
        }
        else
        {
            using var bodyBrush = new SolidBrush(stateColor);
            graphics.FillPath(bodyBrush, bodyPath);
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var font = new Font(
                "Segoe UI",
                Math.Max(7F, size * 0.43F),
                FontStyle.Bold,
                GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(Color.White);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };
            graphics.DrawString(text, font, textBrush, body, format);
        }

        return bitmap;
    }

    private static System.Drawing.Drawing2D.GraphicsPath CreateRoundedIconPath(
        RectangleF bounds,
        float radius)
    {
        var diameter = Math.Min(Math.Min(bounds.Width, bounds.Height), radius * 2F);
        var arc = new RectangleF(bounds.X, bounds.Y, diameter, diameter);
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    private void HookRecovery_OperationalStateChanged(object? sender, EventArgs eventArgs)
    {
        if (_disposed)
            return;

        UpdateHookStatusMenuItem();
        UpdateTrayIcon();
    }

    private void UpdateService_StateChanged(object? sender, AppUpdateState state)
    {
        if (_disposed) return;
        _uiContext.Post(_ =>
        {
            if (_disposed) return;
            UpdateUpdateMenuItem(state);
        }, null);
    }

    private void UpdateUpdateMenuItem(AppUpdateState state)
    {
        if (_updateMenuItem == null) return;
        _updateMenuItem.Text = state.Status switch
        {
            AppUpdateStatus.Checking => _locService.GetString(
                "Update_Checking",
                "Checking for updates…"),
            AppUpdateStatus.Downloading => string.Format(
                _locService.GetString("Update_Downloading", "Downloading update: {0}%"),
                state.ProgressPercent),
            AppUpdateStatus.ReadyToInstall => string.Format(
                _locService.GetString("Update_Restart", "Restart to update to {0}"),
                state.Version),
            AppUpdateStatus.Installing => _locService.GetString(
                "Update_Installing",
                "Installing update…"),
            AppUpdateStatus.Failed => _locService.GetString(
                "Update_Retry",
                "Retry update check"),
            _ => _locService.GetString("Update_Check", "Check for updates")
        };
        _updateMenuItem.Enabled = state.Status is not (
            AppUpdateStatus.Checking or AppUpdateStatus.Downloading or AppUpdateStatus.Installing);
    }

    private void ActivateUpdateMenuItem()
    {
        if (_updateService.State.Status == AppUpdateStatus.ReadyToInstall)
        {
            ApplyReadyUpdate();
            return;
        }

        _ = _updateService.CheckAndDownloadAsync(force: true);
    }

    private void ApplyReadyUpdate()
    {
        if (_updateService.TryStartInstaller())
            Application.Exit();
    }

    private void UpdateHookStatusMenuItem()
    {
        if (_hookStatusMenuItem != null)
        {
            _hookStatusMenuItem.Text = _hookRecoveryCoordinator.IsOperational
                ? _locService.GetString("Tray_HooksActive", "Input hooks: active")
                : _locService.GetString("Tray_HooksReconnecting", "Input hooks: reconnecting…");
        }
    }

    private static void DrawFlag(Graphics g, string langCode, int size)
    {
        // Simple and stylish flags
        if (langCode == "EN" || langCode == "US")
        {
            // US Flag (Simplified)
            g.FillRectangle(Brushes.White, 0, 0, size, size);
            int stripeHeight = Math.Max(1, size / 5);
            for(int i = 0; i < size; i += stripeHeight)
            {
                if ((i / stripeHeight) % 2 == 0) 
                    using (var b = new SolidBrush(Color.FromArgb(178, 34, 52))) g.FillRectangle(b, 0, i, size, stripeHeight);
            }
            using (var b = new SolidBrush(Color.FromArgb(60, 59, 110))) g.FillRectangle(b, 0, 0, size / 2, size / 2);
            g.FillRectangle(Brushes.White, size / 4 - 1, size / 4 - 1, 2, 2); // Star
        }
        else if (langCode == "RU")
        {
            float h = size / 3f;
            g.FillRectangle(Brushes.White, 0, 0, size, h);
            using (var b = new SolidBrush(Color.FromArgb(0, 57, 166))) g.FillRectangle(b, 0, h, size, h);
            using (var b = new SolidBrush(Color.FromArgb(213, 43, 30))) g.FillRectangle(b, 0, h * 2, size, size - h * 2);
        }
        else if (langCode == "UK" || langCode == "UA") // Ukrainian
        {
            float h = size / 2f;
            using (var b = new SolidBrush(Color.FromArgb(0, 87, 183))) g.FillRectangle(b, 0, 0, size, h);
            using (var b = new SolidBrush(Color.FromArgb(255, 215, 0))) g.FillRectangle(b, 0, h, size, size - h);
        }
        else
        {
            g.FillRectangle(Brushes.Gray, 0, 0, size, size);
        }
        // Border is drawn in UpdateTrayIcon
    }

    private ContextMenuStrip CreateContextMenu()
    {
        var menu = new ContextMenuStrip();

        _hookStatusMenuItem = new ToolStripMenuItem
        {
            Enabled = false
        };
        menu.Items.Add(_hookStatusMenuItem);
        menu.Items.Add(new ToolStripSeparator());

        _autoCorrectionMenuItem = new ToolStripMenuItem(
            _locService.GetString("Tray_AutomaticCorrection", "Automatic correction"))
        {
            CheckOnClick = true,
            Checked = _settingsService.Current.AutoConversionEnabled
        };
        _autoCorrectionMenuItem.CheckedChanged += (_, _) =>
        {
            if (_updatingMenuState) return;
            _settingsService.Current.AutoConversionEnabled = _autoCorrectionMenuItem.Checked;
            if (_autoCorrectionMenuItem.Checked)
                _sessionStats?.Resume();
            _settingsService.Save(_settingsService.Current);
            _lastEnabled = _autoCorrectionMenuItem.Checked;
            UpdateTrayIcon();
        };
        menu.Items.Add(_autoCorrectionMenuItem);

        _pause15MenuItem = new ToolStripMenuItem(
            _locService.GetString("Tray_Pause15", "Pause auto-correction for 15 min"),
            null,
            (_, _) => { _sessionStats?.PauseFor(TimeSpan.FromMinutes(15)); UpdateTrayIcon(); });
        _pause60MenuItem = new ToolStripMenuItem(
            _locService.GetString("Tray_Pause60", "Pause auto-correction for 1 hour"),
            null,
            (_, _) => { _sessionStats?.PauseFor(TimeSpan.FromHours(1)); UpdateTrayIcon(); });
        _resumeMenuItem = new ToolStripMenuItem(
            _locService.GetString("Tray_ResumeAutoCorrection", "Resume auto-correction"),
            null,
            (_, _) => { _sessionStats?.Resume(); UpdateTrayIcon(); });
        menu.Items.Add(_pause15MenuItem);
        menu.Items.Add(_pause60MenuItem);
        menu.Items.Add(_resumeMenuItem);

        _appModeAllMenuItem = new ToolStripMenuItem(
            _locService.GetString("Tray_AppModeAll", "All actions allowed"),
            null,
            (_, _) => SetActiveAppMode(AppExclusionMode.AllAllowed));
        _appModeManualMenuItem = new ToolStripMenuItem(
            _locService.GetString("Tray_AppModeManual", "Manual only (no auto-correction)"),
            null,
            (_, _) => SetActiveAppMode(AppExclusionMode.ManualOnly));
        _appModeDisabledMenuItem = new ToolStripMenuItem(
            _locService.GetString("Tray_AppModeDisabled", "Disabled in this app"),
            null,
            (_, _) => SetActiveAppMode(AppExclusionMode.Disabled));
        _activeAppMenuItem = new ToolStripMenuItem(
            _locService.GetString("Tray_ActiveApp", "Active app"))
        {
            Visible = false
        };
        _activeAppMenuItem.DropDownItems.AddRange(
        [
            _appModeAllMenuItem,
            _appModeManualMenuItem,
            _appModeDisabledMenuItem
        ]);
        menu.Items.Add(_activeAppMenuItem);
        menu.Opening += (_, _) => RefreshActiveAppMenu();

        menu.Items.Add(
            _locService.GetString("Settings_UndoAutoCorrection", "Undo last auto-correction"),
            null,
            async (s, e) => await _hotkeyCoordinator.ExecuteActionAsync(LayoutFix.Core.Models.HotkeyAction.Undo));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_locService.GetString("Tray_Translator", "Translator..."), null, (s, e) => OpenTranslator());
        menu.Items.Add(_locService.GetString("Tray_Settings", "Settings..."), null, (s, e) => ShowSettings());
        menu.Items.Add(_locService.GetString("Tray_About", "About..."), null, (s, e) => ShowSettings()); // Assuming About is a tab in Settings
        _updateMenuItem = new ToolStripMenuItem(
            _locService.GetString("Update_Check", "Check for updates"),
            null,
            (_, _) => ActivateUpdateMenuItem());
        menu.Items.Add(_updateMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_locService.GetString("Tray_Exit", "Exit"), null, (s, e) => Application.Exit());

        return menu;
    }

    private void OpenTranslator()
    {
        _translatorWindowProvider.ShowTranslator();
    }

    private void RefreshActiveAppMenu()
    {
        if (_pause15MenuItem != null && _pause60MenuItem != null && _resumeMenuItem != null)
        {
            var autoOn = _settingsService.Current.AutoConversionEnabled;
            var paused = _sessionStats?.IsAutoCorrectionPaused == true;
            _pause15MenuItem.Visible = autoOn && !paused;
            _pause60MenuItem.Visible = autoOn && !paused;
            _resumeMenuItem.Visible = paused;
        }

        if (_activeAppMenuItem == null ||
            _appModeAllMenuItem == null ||
            _appModeManualMenuItem == null ||
            _appModeDisabledMenuItem == null)
        {
            return;
        }

        if (string.IsNullOrEmpty(_lastExternalProcessName))
        {
            _activeAppMenuItem.Visible = false;
            return;
        }

        _activeAppMenuItem.Visible = true;
        _activeAppMenuItem.Text = string.Format(
            _locService.GetString("Tray_ActiveAppFormat", "Active app: {0}"),
            _lastExternalProcessName);
        var mode = AppExclusionPolicy.GetMode(_settingsService.Current, _lastExternalProcessName);
        _appModeAllMenuItem.Checked = mode == AppExclusionMode.AllAllowed;
        _appModeManualMenuItem.Checked = mode == AppExclusionMode.ManualOnly;
        _appModeDisabledMenuItem.Checked = mode == AppExclusionMode.Disabled;
    }

    private void SetActiveAppMode(AppExclusionMode mode)
    {
        if (string.IsNullOrEmpty(_lastExternalProcessName))
            return;

        if (AppExclusionPolicy.SetMode(_settingsService.Current, _lastExternalProcessName, mode))
            _settingsService.Save(_settingsService.Current);
    }

    private void RunStartupFolderSync()
    {
        if (_profileSyncService == null ||
            string.IsNullOrWhiteSpace(_settingsService.Current.ProfileSyncDirectory))
        {
            return;
        }

        var syncResult = _profileSyncService.TrySyncWithFolder(_settingsService.Current);
        if (syncResult.Succeeded && syncResult.SettingsChanged)
            _settingsService.Save(_settingsService.Current);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _hookRecoveryCoordinator.OperationalStateChanged -= HookRecovery_OperationalStateChanged;
        _updateService.StateChanged -= UpdateService_StateChanged;
        _layoutTimer.Stop();
        _layoutTimer.Dispose();
        _caretIndicator?.Dispose();
        _flyout?.Dispose();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
