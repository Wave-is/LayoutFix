using System.Drawing;
using LayoutFix.Core.Interfaces;
using LayoutFix.UI.Controls;

namespace LayoutFix.Services;

public sealed class PopupService : IPopupService, IDisposable
{
    private readonly ISettingsService _settings;
    private readonly Control _dispatcher;
    private bool _disposed;
    private UndoCorrectionHudForm? _activeUndoHud;

    private readonly ILocalizationService? _localization;

    public PopupService(ISettingsService settings, ILocalizationService? localization = null)
    {
        _localization = localization;
        _settings = settings;
        _dispatcher = new Control();
        _ = _dispatcher.Handle;
    }

    public void ShowTranslationPopup(string text) => Dispatch(() =>
    {
        var popup = new TranslationPopupForm(
            text,
            Color.FromArgb(240, 240, 240),
            Color.Black);
        popup.Show();
    });

    public void OfferCorrectedCopy(string text) => Dispatch(() =>
    {
        var caption = _localization?.GetString("Manual_CopyCorrected", "Copy corrected text") ?? "Copy corrected text";
        new TranslationPopupForm(caption, Color.FromArgb(45, 48, 54), Color.White,
            autoCloseMilliseconds: 12_000, clipboardText: text).Show();
    });

    public void ShowStatus(string message, bool isError = false)
    {
        if (!_settings.Current.NotificationsEnabled || string.IsNullOrWhiteSpace(message))
            return;

        Dispatch(() =>
        {
            var popup = new TranslationPopupForm(
                message,
                isError ? Color.FromArgb(96, 35, 35) : Color.FromArgb(45, 48, 54),
                Color.White,
                autoCloseMilliseconds: 2_500,
                copyOnClick: false);
            popup.Show();
        });
    }

    public void ShowAutoCorrectionHud(
        string originalWord,
        string correctedWord,
        Action onUndo,
        Action onAddException) => Dispatch(() =>
    {
        if (!_settings.Current.AutoCorrectionUndoHudEnabled)
            return;

        if (_activeUndoHud is { IsDisposed: false })
        {
            _activeUndoHud.Close();
            _activeUndoHud.Dispose();
        }

        var isDark = LayoutFix.UI.ThemeManager.IsDarkTheme(_settings.Current.AppTheme);
        var hud = new UndoCorrectionHudForm(
            originalWord,
            correctedWord,
            onUndo,
            onAddException,
            _localization,
            isDark);
        _activeUndoHud = hud;
        hud.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_activeUndoHud, hud))
                _activeUndoHud = null;
        };
        hud.ShowInactive();
    });

    private void Dispatch(Action action)
    {
        if (_disposed || _dispatcher.IsDisposed) return;
        try
        {
            if (_dispatcher.InvokeRequired)
                _dispatcher.BeginInvoke(action);
            else
                action();
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_activeUndoHud is { IsDisposed: false })
            _activeUndoHud.Dispose();
        _dispatcher.Dispose();
    }
}
