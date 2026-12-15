using System;
using System.Threading;
using System.Windows.Forms;
using LayoutFix.Core.Interfaces;
using LayoutFix.Core.Models;
using LayoutFix.Infrastructure.Native;
using LayoutFix.UI;

namespace LayoutFix.Services;

public sealed class QuickActionPaletteProvider : IQuickActionPaletteProvider, IDisposable
{
    private readonly ISettingsService _settings;
    private readonly ILocalizationService _localization;
    private readonly ILoggerService _logger;
    private readonly SynchronizationContext _uiContext;
    private readonly int _uiThreadId;
    private QuickActionPaletteForm? _form;
    private volatile bool _disposing;

    public QuickActionPaletteProvider(
        ISettingsService settings,
        ILocalizationService localization,
        ILoggerService logger)
    {
        _settings = settings;
        _localization = localization;
        _logger = logger;
        _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _uiThreadId = Environment.CurrentManagedThreadId;
    }

    public void ShowPalette(Action<HotkeyAction> onActionSelected)
    {
        ArgumentNullException.ThrowIfNull(onActionSelected);
        if (_disposing) return;

        var previousForeground = Win32.GetForegroundWindow();
        if (Environment.CurrentManagedThreadId != _uiThreadId)
        {
            _uiContext.Post(
                static state =>
                {
                    var request = ((QuickActionPaletteProvider Provider, IntPtr PreviousForeground, Action<HotkeyAction> Callback))state!;
                    request.Provider.TryShowOnUiThread(request.PreviousForeground, request.Callback);
                },
                (this, previousForeground, onActionSelected));
            return;
        }

        TryShowOnUiThread(previousForeground, onActionSelected);
    }

    private void TryShowOnUiThread(IntPtr previousForeground, Action<HotkeyAction> onActionSelected)
    {
        if (_disposing) return;
        try
        {
            if (_form == null || _form.IsDisposed)
                _form = new QuickActionPaletteForm(_settings, _localization);

            _form.ShowForSelection(previousForeground, onActionSelected);
        }
        catch (Exception ex)
        {
            _logger.LogError("Quick action palette failed to open", ex);
        }
    }

    public void Dispose()
    {
        if (_disposing) return;
        _disposing = true;

        var form = Interlocked.Exchange(ref _form, null);
        if (form == null || form.IsDisposed) return;

        if (Environment.CurrentManagedThreadId == _uiThreadId)
        {
            form.Dispose();
        }
        else
        {
            _uiContext.Post(static state => ((QuickActionPaletteForm)state!).Dispose(), form);
        }
    }
}
