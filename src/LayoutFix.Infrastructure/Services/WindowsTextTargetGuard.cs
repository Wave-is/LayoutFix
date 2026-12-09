using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Text;
using System.Diagnostics;
using LayoutFix.Core.Interfaces;
using LayoutFix.Core.Models;
using LayoutFix.Infrastructure.Native;

namespace LayoutFix.Infrastructure.Services;

/// <summary>
/// Fails closed when the focused accessibility element cannot be inspected.
/// The single probe gate prevents a broken UI Automation provider from
/// exhausting ThreadPool threads or stalling keyboard processing.
/// </summary>
public sealed class WindowsTextTargetGuard : ITextTargetGuard, IDisposable
{
    private const int ProbeTimeoutMilliseconds = 800;
    private const int ChromiumProbeTimeoutMilliseconds = 2_500;
    private const int SelectionProbeTimeoutMilliseconds = 300;
    private const int ChromiumFocusProbeAttempts = 4;
    private const int ChromiumFocusProbeRetryDelayMilliseconds = 40;
    private static readonly TimeSpan BusyWarningThrottle = TimeSpan.FromSeconds(2);
    private readonly IActiveWindowProvider _activeWindow;
    private readonly ILoggerService _logger;
    private readonly SemaphoreSlim _probeGate = new(1, 1);
    private readonly SemaphoreSlim _selectionProbeGate = new(1, 1);
    private readonly Func<ActiveWindowContext, bool> _probe;
    private readonly Func<nint, bool?> _nativeProbe;
    private readonly Func<uint, TargetInputAccess> _integrityProbe;
    private readonly Func<ActiveWindowContext, bool> _compatibilityFallbackProbe;
    private readonly Func<ActiveWindowContext, bool> _focusRetryCandidate;
    private readonly ISettingsService? _settingsService;
    private long _lastBusyWarningTimestamp;
    private long _lastHigherIntegrityWarningTimestamp;
    private long _lastUnavailableIntegrityWarningTimestamp;
    private volatile bool _disposed;

    public WindowsTextTargetGuard(
        IActiveWindowProvider activeWindow,
        ILoggerService logger)
        : this(
            activeWindow,
            logger,
            ProbeAutomationFocusedElement,
            ProbeNativeEdit,
            WindowsCompatibilityProbe.GetTargetInputAccess,
            settingsService: null)
    {
    }

    public WindowsTextTargetGuard(
        IActiveWindowProvider activeWindow,
        ILoggerService logger,
        ISettingsService settingsService)
        : this(
            activeWindow,
            logger,
            context => ProbeAutomationFocusedElement(
                context,
                logger,
                () => settingsService.Current.LoggingEnabled),
            ProbeNativeEdit,
            WindowsCompatibilityProbe.GetTargetInputAccess,
            settingsService)
    {
    }

    internal WindowsTextTargetGuard(
        IActiveWindowProvider activeWindow,
        ILoggerService logger,
        Func<ActiveWindowContext, bool> probe)
        : this(activeWindow, logger, probe, _ => null, _ => TargetInputAccess.Allowed, null)
    {
    }

    internal WindowsTextTargetGuard(
        IActiveWindowProvider activeWindow,
        ILoggerService logger,
        Func<ActiveWindowContext, bool> probe,
        Func<nint, bool?> nativeProbe)
        : this(
            activeWindow,
            logger,
            probe,
            nativeProbe,
            _ => TargetInputAccess.Allowed,
            null)
    {
    }

    internal WindowsTextTargetGuard(
        IActiveWindowProvider activeWindow,
        ILoggerService logger,
        Func<ActiveWindowContext, bool> probe,
        Func<nint, bool?> nativeProbe,
        Func<uint, TargetInputAccess> integrityProbe,
        ISettingsService? settingsService = null,
        Func<ActiveWindowContext, bool>? compatibilityFallbackProbe = null,
        Func<ActiveWindowContext, bool>? focusRetryCandidate = null)
    {
        _activeWindow = activeWindow;
        _logger = logger;
        _probe = probe;
        _nativeProbe = nativeProbe;
        _integrityProbe = integrityProbe;
        _settingsService = settingsService;
        _compatibilityFallbackProbe = compatibilityFallbackProbe ?? ProbeChromiumRootPane;
        _focusRetryCandidate = focusRetryCandidate ?? IsChromiumTopLevelWindow;
    }

    public async Task<bool> CanModifyAsync(
        ActiveWindowContext context,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!context.IsValid || !_activeWindow.IsSameActiveWindow(context))
        {
            LogSupportDiagnostic("rejected", "active-window-context-invalid");
            return false;
        }

        LogSupportDiagnostic(
            "started",
            "target-probe",
            $"ForegroundClass={DiagnosticValue(WindowClass(context.ForegroundWindow))}; " +
            $"FocusedClass={DiagnosticValue(WindowClass(context.FocusedWindow))}");

        try
        {
            switch (_integrityProbe(context.ProcessId))
            {
                case TargetInputAccess.Allowed:
                    break;
                case TargetInputAccess.HigherIntegrity:
                    LogWarningThrottled(
                        ref _lastHigherIntegrityWarningTimestamp,
                        "Target process has higher integrity; operation rejected.");
                    LogSupportDiagnostic("rejected", "higher-integrity-target");
                    return false;
                default:
                    LogWarningThrottled(
                        ref _lastUnavailableIntegrityWarningTimestamp,
                        "Target process integrity is unavailable; operation rejected.");
                    LogSupportDiagnostic("rejected", "target-integrity-unavailable");
                    return false;
            }
        }
        catch (Exception exception)
        {
            _logger.LogError("Target process integrity probe failed", exception);
            LogSupportDiagnostic(
                "failed",
                "integrity-probe-exception",
                $"ExceptionType={DiagnosticValue(exception.GetType().FullName)}; HResult=0x{exception.HResult:X8}");
            return false;
        }

        if (!await _probeGate.WaitAsync(0, cancellationToken))
        {
            LogBusyWarningThrottled();
            LogSupportDiagnostic("rejected", "accessibility-probe-busy");
            return false;
        }

        var releaseGate = true;
        try
        {
            // Standard native edits have a bounded non-accessibility path. Keep it
            // on the calling worker so a cold/starved ThreadPool cannot turn a
            // writable field into a false UI Automation timeout.
            var nativeResult = _nativeProbe(context.FocusedWindow);
            if (nativeResult.HasValue)
            {
                var sameWindow = _activeWindow.IsSameActiveWindow(context);
                var accepted = nativeResult.Value && sameWindow;
                LogSupportDiagnostic(
                    accepted ? "accepted" : "rejected",
                    nativeResult.Value ? "native-edit-focus-recheck" : "native-edit-not-writable",
                    $"Probe=native; SameWindow={sameWindow}");
                return accepted;
            }

            var retryTransientFocus = _focusRetryCandidate(context);
            var probeTimeoutMilliseconds = retryTransientFocus
                ? ChromiumProbeTimeoutMilliseconds
                : ProbeTimeoutMilliseconds;
            var probeTask = Task.Run(
                () => ProbeTargetWithBoundedFocusRetry(context, retryTransientFocus),
                CancellationToken.None);
            var completed = await Task.WhenAny(
                probeTask,
                Task.Delay(
                    TimeSpan.FromMilliseconds(probeTimeoutMilliseconds),
                    cancellationToken));
            if (completed != probeTask)
            {
                releaseGate = false;
                _ = probeTask.ContinueWith(
                    CompleteTimedOutProbe,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                cancellationToken.ThrowIfCancellationRequested();
                _logger.LogWarning("Text target safety probe timed out; operation rejected.");
                LogSupportDiagnostic(
                    "rejected",
                    "accessibility-probe-timeout",
                    $"Probe=uia; TimeoutMs={probeTimeoutMilliseconds}");
                return false;
            }

            var probeResult = await probeTask;
            var editable = probeResult.Editable;
            var focusMatches = _activeWindow.IsSameActiveWindow(context);
            var compatibilityFallback = probeResult.CompatibilityFallback && focusMatches;
            var result = (editable || compatibilityFallback) && focusMatches;
            LogSupportDiagnostic(
                result ? "accepted" : "rejected",
                editable
                    ? probeResult.Attempts > 1
                        ? "uia-focus-retry"
                        : "uia-focus-recheck"
                    : compatibilityFallback
                        ? "chromium-root-pane-fallback"
                        : "uia-target-not-editable",
                $"Probe={(compatibilityFallback ? "chromium-fallback" : "uia")}; " +
                $"FocusAttempts={probeResult.Attempts}; SameWindow={focusMatches}");
            return result;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError("Text target safety probe failed", exception);
            LogSupportDiagnostic(
                "failed",
                "target-probe-exception",
                $"ExceptionType={DiagnosticValue(exception.GetType().FullName)}; HResult=0x{exception.HResult:X8}");
            return false;
        }
        finally
        {
            if (releaseGate)
                _probeGate.Release();
        }
    }

    private TargetProbeResult ProbeTargetWithBoundedFocusRetry(
        ActiveWindowContext context,
        bool retryTransientFocus)
    {
        var maximumAttempts = retryTransientFocus ? ChromiumFocusProbeAttempts : 1;
        for (var attempt = 1; attempt <= maximumAttempts; attempt++)
        {
            if (_probe(context))
                return new TargetProbeResult(Editable: true, CompatibilityFallback: false, attempt);

            // Preserve the narrow, existing Chromium root-pane compatibility
            // path without delaying it. Other transient Chromium/Electron panes
            // remain rejected and get a few milliseconds to settle on the real
            // writable control before the operation fails closed.
            if (_compatibilityFallbackProbe(context))
                return new TargetProbeResult(Editable: false, CompatibilityFallback: true, attempt);

            if (attempt < maximumAttempts)
                Thread.Sleep(ChromiumFocusProbeRetryDelayMilliseconds);
        }

        return new TargetProbeResult(
            Editable: false,
            CompatibilityFallback: false,
            maximumAttempts);
    }

    private readonly record struct TargetProbeResult(
        bool Editable,
        bool CompatibilityFallback,
        int Attempts);

    public async Task<TextSelectionAvailability> GetSelectionAvailabilityAsync(
        ActiveWindowContext context,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!context.IsValid || !_activeWindow.IsSameActiveWindow(context))
            return TextSelectionAvailability.Unknown;

        if (!_selectionProbeGate.Wait(0))
            return TextSelectionAvailability.Unknown;

        var releaseGate = true;
        try
        {
            var nativeSelection = ProbeNativeSelection(context.FocusedWindow);
            if (nativeSelection.HasValue)
            {
                var result = nativeSelection.Value
                    ? TextSelectionAvailability.Present
                    : TextSelectionAvailability.None;
                LogSupportDiagnostic(
                    "observed",
                    "selection-availability",
                    $"Probe=native; Availability={result}");
                return _activeWindow.IsSameActiveWindow(context)
                    ? result
                    : TextSelectionAvailability.Unknown;
            }

            var probeTask = Task.Run(
                () => ProbeAutomationSelection(context),
                CancellationToken.None);
            var completed = await Task.WhenAny(
                probeTask,
                Task.Delay(
                    TimeSpan.FromMilliseconds(SelectionProbeTimeoutMilliseconds),
                    cancellationToken));
            if (completed != probeTask)
            {
                releaseGate = false;
                _ = probeTask.ContinueWith(
                    task =>
                    {
                        _ = task.Exception;
                        _selectionProbeGate.Release();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                cancellationToken.ThrowIfCancellationRequested();
                LogSupportDiagnostic(
                    "observed",
                    "selection-availability",
                    $"Probe=uia; Availability=Unknown; TimeoutMs={SelectionProbeTimeoutMilliseconds}");
                return TextSelectionAvailability.Unknown;
            }

            var availability = await probeTask;
            if (!_activeWindow.IsSameActiveWindow(context))
                availability = TextSelectionAvailability.Unknown;
            LogSupportDiagnostic(
                "observed",
                "selection-availability",
                $"Probe=uia; Availability={availability}");
            return availability;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError("Text selection availability probe failed", exception);
            return TextSelectionAvailability.Unknown;
        }
        finally
        {
            if (releaseGate)
                _selectionProbeGate.Release();
        }
    }

    public Task<TextSelectionReadResult> RecheckSelectionAsync(ActiveWindowContext context, CancellationToken token) =>
        ReadSelectionAsync(context, false, token);

    public Task<TextSelectionReadResult> TryReadSelectedTextAsync(
        ActiveWindowContext context,
        CancellationToken cancellationToken = default) => ReadSelectionAsync(context, true, cancellationToken);

    private async Task<TextSelectionReadResult> ReadSelectionAsync(
        ActiveWindowContext context, bool inspectWord, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!context.IsValid || !_activeWindow.IsSameActiveWindow(context))
        {
            return TextSelectionReadResult.Unsupported;
        }

        var releaseGate = false;
        try
        {
            try
            {
                if (_integrityProbe(context.ProcessId) != TargetInputAccess.Allowed)
                    return TextSelectionReadResult.Unsupported;
            }
            catch (Exception exception)
            {
                _logger.LogError("Target process integrity probe failed during selection read", exception);
                return TextSelectionReadResult.Unsupported;
            }

            // Classic Edit and its WinForms wrapper have authoritative UTF-16
            // selection offsets even when the accessibility provider is busy.
            var cls = WindowClass(context.FocusedWindow);
            if ((string.Equals(cls, "Edit", StringComparison.OrdinalIgnoreCase) ||
                 cls.StartsWith("WindowsForms10.EDIT.app.", StringComparison.OrdinalIgnoreCase)) &&
                Win32.GetWindowThreadProcessId(context.FocusedWindow, out var owner) != 0 &&
                owner == context.ProcessId && ProbeNativeEdit(context.FocusedWindow) == true &&
                AdobeInlineRenameTextAdapter.TryReadNativeEditSelection(context.FocusedWindow,
                    out var value, out var selected, out var start) &&
                _activeWindow.IsSameActiveWindow(context))
            {
                LogSupportDiagnostic("observed", "selection-text",
                    $"Probe=native-edit; Supported=True; Safe=True; Length={selected.Length}");
                var native = TextSelectionReadResult.Verified(selected);
                if (selected.Length != 0) return native;
                native = native with { IsConfirmedCaret = true };
                return inspectWord ? WithCaretWord(native,
                    value[Math.Max(0, start - 257)..start],
                    value[start..Math.Min(value.Length, start + 257)]) : native;
            }
            if (!_selectionProbeGate.Wait(0)) return TextSelectionReadResult.Unsupported;
            releaseGate = true;
            var probeTask = Task.Run(
                () => ProbeAutomationSelectedText(
                    context,
                    inspectWord,
                    _logger,
                    () => _settingsService?.Current.LoggingEnabled == true),
                CancellationToken.None);
            var completed = await Task.WhenAny(
                probeTask,
                Task.Delay(
                    TimeSpan.FromMilliseconds(SelectionProbeTimeoutMilliseconds),
                    cancellationToken));
            if (completed != probeTask)
            {
                releaseGate = false;
                _ = probeTask.ContinueWith(
                    task =>
                    {
                        _ = task.Exception;
                        _selectionProbeGate.Release();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                cancellationToken.ThrowIfCancellationRequested();
                LogSupportDiagnostic(
                    "observed",
                    "selection-text",
                    $"Probe=uia; Supported=False; TimeoutMs={SelectionProbeTimeoutMilliseconds}");
                return TextSelectionReadResult.Unsupported;
            }

            var result = await probeTask;
            if (!_activeWindow.IsSameActiveWindow(context))
                result = TextSelectionReadResult.Unsupported;
            LogSupportDiagnostic(
                "observed",
                "selection-text",
                $"Probe=uia; Supported={result.IsSupported}; Safe={result.IsSafeToModify}; " +
                $"Length={result.Text?.Length ?? 0}");
            return result;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError("Text selection read probe failed", exception);
            return TextSelectionReadResult.Unsupported;
        }
        finally
        {
            if (releaseGate)
                _selectionProbeGate.Release();
        }
    }

    private void CompleteTimedOutProbe(Task<TargetProbeResult> probeTask)
    {
        try
        {
            _ = probeTask.GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            if (!_disposed)
                _logger.LogError("Text target safety probe failed after its timeout", exception);
        }
        finally
        {
            _probeGate.Release();
        }
    }

    private void LogBusyWarningThrottled()
        => LogWarningThrottled(
            ref _lastBusyWarningTimestamp,
            "Text target safety probe is busy; operation rejected.");

    private void LogWarningThrottled(ref long timestamp, string message)
    {
        var now = Stopwatch.GetTimestamp();
        while (true)
        {
            var previous = Volatile.Read(ref timestamp);
            if (previous != 0 &&
                Stopwatch.GetElapsedTime(previous, now) < BusyWarningThrottle)
            {
                return;
            }

            if (Interlocked.CompareExchange(
                    ref timestamp,
                    now,
                    previous) == previous)
            {
                _logger.LogWarning(message);
                return;
            }
        }
    }

    private static bool ProbeAutomationFocusedElement(ActiveWindowContext context) =>
        ProbeAutomationFocusedElement(context, logger: null, diagnosticsEnabled: null);

    private static bool ProbeAutomationFocusedElement(
        ActiveWindowContext context,
        ILoggerService? logger,
        Func<bool>? diagnosticsEnabled)
    {
        var element = AutomationElement.FocusedElement;
        if (element == null)
        {
            LogAutomationDiagnostic(logger, diagnosticsEnabled, "FocusedElement=unavailable");
            return false;
        }

        if (!BelongsToTarget(element, context))
        {
            LogAutomationDiagnostic(logger, diagnosticsEnabled, "ProcessMatch=False");
            return false;
        }

        var current = element.Current;
        var hasWritableValuePattern = false;
        if (element.TryGetCurrentPattern(
                ValuePattern.Pattern,
                out var valuePatternObject) &&
            valuePatternObject is ValuePattern valuePattern)
        {
            hasWritableValuePattern = !valuePattern.Current.IsReadOnly;
        }

        // Browser contenteditable and document-style editors commonly expose
        // TextPattern rather than ValuePattern. Edit/Document are the usual
        // shapes; Chromium Group editors require the explicit writable-range
        // probe below. Buttons, unrelated panes and Adobe canvases fail closed.
        var isEditOrDocument = current.ControlType is not null &&
            (current.ControlType == ControlType.Edit ||
             current.ControlType == ControlType.Document);
        var hasTextPattern = element.TryGetCurrentPattern(TextPattern.Pattern, out var textPatternObject);
        var writableGroup = ProbeWritableChromiumGroup(
            context, current, textPatternObject as TextPattern, logger, diagnosticsEnabled, out _);
        var accepted = IsEditableAutomationTarget(
            current.IsEnabled,
            current.IsKeyboardFocusable,
            current.IsPassword,
            hasWritableValuePattern,
            isEditOrDocument,
            hasTextPattern,
            writableGroup);
        if (accepted && current.ProcessId != context.ProcessId && !hasWritableValuePattern)
            accepted = HasWritableSelection(textPatternObject as TextPattern);
        LogAutomationDiagnostic(
            logger,
            diagnosticsEnabled,
            $"ProcessMatch=True; ControlType={DiagnosticValue(current.ControlType?.ProgrammaticName)}; " +
            $"Class={DiagnosticValue(current.ClassName)}; Enabled={current.IsEnabled}; " +
            $"KeyboardFocusable={current.IsKeyboardFocusable}; Password={current.IsPassword}; " +
            $"WritableValuePattern={hasWritableValuePattern}; EditOrDocument={isEditOrDocument}; " +
            $"TextPattern={hasTextPattern}; Editable={accepted}");
        return accepted;
    }

    internal static bool IsEditableAutomationTarget(
        bool isEnabled,
        bool isKeyboardFocusable,
        bool isPassword,
        bool hasWritableValuePattern,
        bool isEditOrDocument,
        bool hasTextPattern,
        bool hasVerifiedWritableGroup = false) =>
        isEnabled &&
        isKeyboardFocusable &&
        !isPassword &&
        (hasWritableValuePattern || (isEditOrDocument && hasTextPattern) ||
         (hasVerifiedWritableGroup && hasTextPattern));

    private static bool ProbeWritableChromiumGroup(
        ActiveWindowContext context,
        AutomationElement.AutomationElementInformation current,
        TextPattern? textPattern,
        ILoggerService? logger,
        Func<bool>? diagnosticsEnabled,
        out TextPatternRange? verifiedSelection)
    {
        // TextPattern alone does not prove editability. Chromium also exposes it
        // on ordinary page groups; require explicitly writable text ranges.
        verifiedSelection = null;
        if (current.ControlType != ControlType.Group || textPattern == null ||
            !current.IsEnabled || !current.IsKeyboardFocusable ||
            !current.HasKeyboardFocus || current.IsPassword ||
            !(IsChromiumGroupCandidate(WindowClass(context.ForegroundWindow),
                current.ProcessId == context.ProcessId, true, current.HasKeyboardFocus) || IsChromeWidget(context.FocusedWindow)))
            return false;

        try
        {
            var selections = textPattern.GetSelection();
            var documentReadOnly = textPattern.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
            var selectionReadOnly = selections.Length == 1
                ? selections[0].GetAttributeValue(TextPattern.IsReadOnlyAttribute)
                : null;
            var accepted = IsWritableChromiumGroupRange(
                documentReadOnly, selectionReadOnly, selections.Length) ||
                (ReferenceEquals(documentReadOnly, TextPattern.MixedAttributeValue) &&
                 selections.Length == 1 && selectionReadOnly is false &&
                 selections[0].CompareEndpoints(TextPatternRangeEndpoint.Start,
                     selections[0], TextPatternRangeEndpoint.End) < 0);
            if (accepted)
                verifiedSelection = selections[0];
            LogAutomationDiagnostic(logger, diagnosticsEnabled,
                $"GroupRangeProbe=True; DocumentReadOnly={DescribeReadOnlyAttribute(documentReadOnly)}; " +
                $"SelectionReadOnly={DescribeReadOnlyAttribute(selectionReadOnly)}; " +
                $"SelectionCount={selections.Length}; WritableGroup={accepted}");
            return accepted;
        }
        catch (Exception exception)
        {
            LogAutomationDiagnostic(logger, diagnosticsEnabled,
                $"GroupRangeProbe=True; WritableGroup=False; ExceptionType={DiagnosticValue(exception.GetType().FullName)}");
            return false;
        }
    }

    internal static bool IsWritableChromiumGroupRange(
        object? documentReadOnly, object? selectionReadOnly, int selectionCount) =>
        selectionCount == 1 && documentReadOnly is false && selectionReadOnly is false;

    internal static bool IsChromiumGroupCandidate(
        string foregroundClass, bool processMatch, bool isGroup, bool hasKeyboardFocus) =>
        processMatch && isGroup && hasKeyboardFocus &&
        string.Equals(foregroundClass, "Chrome_WidgetWin_1", StringComparison.Ordinal);

    private static string DescribeReadOnlyAttribute(object? value) =>
        value is bool readOnly ? readOnly.ToString() : "unknown-or-mixed";

    private static bool ProbeChromiumRootPane(ActiveWindowContext context)
    {
        try
        {
            var element = AutomationElement.FocusedElement;
            if (element == null)
                return false;

            var current = element.Current;
            return IsChromiumRootPaneFallbackCandidate(
                WindowClass(context.ForegroundWindow),
                current.ProcessId,
                context.ProcessId,
                current.IsPassword,
                current.ControlType == ControlType.Pane,
                current.ClassName);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsChromiumTopLevelWindow(ActiveWindowContext context) =>
        IsChromeWidget(context.ForegroundWindow);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsChild(nint parent, nint child);

    private static bool HasWritableSelection(TextPattern? pattern)
    {
        if (pattern == null) return false;
        var ranges = pattern.GetSelection();
        return ranges.Length == 1 && ranges[0].GetAttributeValue(TextPattern.IsReadOnlyAttribute) is false &&
            pattern.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is false;
    }

    private static bool BelongsToTarget(AutomationElement element, ActiveWindowContext context)
    {
        var pid = element.Current.ProcessId;
        if (pid == context.ProcessId) return true;
        if (pid <= 0 || WindowsCompatibilityProbe.GetTargetInputAccess((uint)pid) != TargetInputAccess.Allowed ||
            Win32.GetForegroundWindow() != context.ForegroundWindow ||
            (context.FocusedWindow != context.ForegroundWindow && !IsChild(context.ForegroundWindow, context.FocusedWindow)))
            return false;
        var node = element;
        for (int depth = 0; node != null && depth < 16; depth++, node = TreeWalker.RawViewWalker.GetParent(node))
        {
            var hwnd = (nint)node.Current.NativeWindowHandle;
            if (hwnd == 0) continue;
            return hwnd == context.FocusedWindow || IsChild(context.FocusedWindow, hwnd);
        }
        return false;
    }

    public async Task<bool> CanCopyExplicitSelectionAsync(ActiveWindowContext context, CancellationToken token)
    {
        if (!context.IsValid || !_activeWindow.IsSameActiveWindow(context) ||
            _integrityProbe(context.ProcessId) != TargetInputAccess.Allowed ||
            !_selectionProbeGate.Wait(0)) return false;
        var probe = Task.Run(() =>
        {
            var focused = AutomationElement.FocusedElement;
            if (focused == null || !BelongsToTarget(focused, context)) return false;
            var current = focused.Current;
            if (!current.IsEnabled || current.IsPassword) return false;
            if (current.ControlType != ControlType.Document && current.ControlType != ControlType.Edit &&
                current.ControlType != ControlType.Group && current.ControlType != ControlType.Text) return false;
            if (focused.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) && pattern is TextPattern text)
            {
                var ranges = text.GetSelection();
                return ranges.Length == 1 && ranges[0].CompareEndpoints(TextPatternRangeEndpoint.Start,
                    ranges[0], TextPatternRangeEndpoint.End) < 0;
            }
            // Chromium can expose a focused selectable DOM group without TextPattern.
            // This authorizes only Ctrl+C; never treat its clipboard response as write permission.
            return (current.ControlType == ControlType.Document || current.ControlType == ControlType.Group) &&
                current.HasKeyboardFocus && IsChromeWidget(context.FocusedWindow);
        });
        // A stalled provider retains its single probe slot until it actually exits.
        _ = probe.ContinueWith(t => { _ = t.Exception; _selectionProbeGate.Release(); },
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        try { return await probe.WaitAsync(TimeSpan.FromMilliseconds(SelectionProbeTimeoutMilliseconds), token)
                && _activeWindow.IsSameActiveWindow(context); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return false; }
    }

    private static bool IsChromeWidget(nint window) =>
        string.Equals(
            WindowClass(window),
            "Chrome_WidgetWin_1",
            StringComparison.Ordinal);

    internal static bool IsChromiumRootPaneFallbackCandidate(
        string foregroundClass,
        int focusedProcessId,
        uint expectedProcessId,
        bool isPassword,
        bool isPane,
        string? focusedClass) =>
        expectedProcessId != 0 &&
        focusedProcessId == checked((int)expectedProcessId) &&
        !isPassword &&
        isPane &&
        string.Equals(
            foregroundClass,
            "Chrome_WidgetWin_1",
            StringComparison.Ordinal) &&
        string.Equals(
            focusedClass,
            "Chrome_WidgetWin_1",
            StringComparison.Ordinal);

    private static bool? ProbeNativeEdit(nint focusedWindow)
    {
        if (focusedWindow == 0)
            return false;

        var className = new StringBuilder(256);
        if (Win32.GetClassName(focusedWindow, className, className.Capacity) == 0)
            return null;
        if (!className.ToString().Contains("Edit", StringComparison.OrdinalIgnoreCase))
            return null;

        var style = Win32.GetWindowLongPtr(focusedWindow, Win32.GWL_STYLE).ToInt64();
        if (!IsWritableNativeEditStyle(style))
            return false;

        var sent = Win32.SendMessageTimeout(
            focusedWindow,
            Win32.EM_GETPASSWORDCHAR,
            IntPtr.Zero,
            IntPtr.Zero,
            Win32.SMTO_BLOCK | Win32.SMTO_ABORTIFHUNG,
            100,
            out var passwordCharacter);
        return sent == IntPtr.Zero ? false : passwordCharacter == IntPtr.Zero;
    }

    private static bool? ProbeNativeSelection(nint focusedWindow)
    {
        if (focusedWindow == 0)
            return null;

        var className = new StringBuilder(256);
        if (Win32.GetClassName(focusedWindow, className, className.Capacity) == 0 ||
            !className.ToString().Contains("Edit", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var sent = Win32.SendMessageTimeout(
            focusedWindow,
            Win32.EM_GETSEL,
            IntPtr.Zero,
            IntPtr.Zero,
            Win32.SMTO_BLOCK | Win32.SMTO_ABORTIFHUNG,
            100,
            out var selectionResult);
        if (sent == IntPtr.Zero)
            return null;

        var packedRange = unchecked((uint)selectionResult.ToInt64());
        var start = (int)(packedRange & 0xFFFF);
        var end = (int)(packedRange >> 16);
        return end > start;
    }

    private static TextSelectionAvailability ProbeAutomationSelection(
        ActiveWindowContext context)
    {
        var element = AutomationElement.FocusedElement;
        if (element == null || !BelongsToTarget(element, context) ||
            !element.TryGetCurrentPattern(TextPattern.Pattern, out var patternObject) ||
            patternObject is not TextPattern textPattern)
        {
            return TextSelectionAvailability.Unknown;
        }

        var selections = textPattern.GetSelection();
        if (selections.Length != 1)
            return TextSelectionAvailability.Unknown;

        return string.IsNullOrEmpty(selections[0].GetText(1))
            ? TextSelectionAvailability.None
            : TextSelectionAvailability.Present;
    }

    private static TextSelectionReadResult ProbeAutomationSelectedText(
        ActiveWindowContext context,
        bool inspectWord,
        ILoggerService? logger = null,
        Func<bool>? diagnosticsEnabled = null)
    {
        // Acquire metadata once per probe, not once per property access across
        // the browser process. Never reuse this snapshot for the next operation.
        var request = new CacheRequest { TreeScope = TreeScope.Element };
        request.Add(AutomationElement.ControlTypeProperty);
        request.Add(AutomationElement.ClassNameProperty);
        request.Add(AutomationElement.IsEnabledProperty);
        request.Add(AutomationElement.IsKeyboardFocusableProperty);
        request.Add(AutomationElement.HasKeyboardFocusProperty);
        request.Add(AutomationElement.IsPasswordProperty);
        request.Add(AutomationElement.ProcessIdProperty);
        request.Add(ValuePattern.Pattern);
        request.Add(ValuePattern.IsReadOnlyProperty);
        request.Add(TextPattern.Pattern);
        AutomationElement? element;
        using (request.Activate()) element = AutomationElement.FocusedElement;
        if (element == null)
        {
            LogAutomationDiagnostic(logger, diagnosticsEnabled, "FocusedElement=unavailable");
            return TextSelectionReadResult.Unsupported;
        }

        var current = element.Cached;
        if (!BelongsToTarget(element, context))
        {
            LogAutomationDiagnostic(logger, diagnosticsEnabled, "ProcessMatch=False");
            return TextSelectionReadResult.Unsupported;
        }

        var hasWritableValuePattern = false;
        if (element.TryGetCachedPattern(
                ValuePattern.Pattern,
                out var valuePatternObject) &&
            valuePatternObject is ValuePattern valuePattern)
        {
            hasWritableValuePattern = !valuePattern.Cached.IsReadOnly;
        }

        var isEditOrDocument = current.ControlType is not null &&
            (current.ControlType == ControlType.Edit ||
             current.ControlType == ControlType.Document);
        var hasTextPattern = element.TryGetCachedPattern(
            TextPattern.Pattern,
            out var patternObject);
        var writableGroup = ProbeWritableChromiumGroup(
            context, current, patternObject as TextPattern, logger, diagnosticsEnabled, out var verifiedGroupSelection);
        var editable = IsEditableAutomationTarget(
            current.IsEnabled,
            current.IsKeyboardFocusable,
            current.IsPassword,
            hasWritableValuePattern,
            isEditOrDocument,
            hasTextPattern,
            writableGroup);
        if (editable && current.ProcessId != context.ProcessId && !hasWritableValuePattern)
            editable = HasWritableSelection(patternObject as TextPattern);
        LogAutomationDiagnostic(
            logger,
            diagnosticsEnabled,
            $"ProcessMatch=True; ControlType={DiagnosticValue(current.ControlType?.ProgrammaticName)}; " +
            $"Class={DiagnosticValue(current.ClassName)}; Enabled={current.IsEnabled}; " +
            $"KeyboardFocusable={current.IsKeyboardFocusable}; Password={current.IsPassword}; " +
            $"WritableValuePattern={hasWritableValuePattern}; EditOrDocument={isEditOrDocument}; " +
            $"TextPattern={hasTextPattern}; Editable={editable}; CombinedSelectionProbe=True");
        if (!editable || patternObject is not TextPattern textPattern)
            return TextSelectionReadResult.Unsupported;

        // Read the same range whose attributes were verified, not a second
        // potentially changed selection. This also avoids another UIA round trip.
        if (verifiedGroupSelection != null)
            return ReadVerifiedRange(verifiedGroupSelection, inspectWord);

        var selections = textPattern.GetSelection();
        return selections.Length == 1
            ? ReadVerifiedRange(selections[0], inspectWord)
            : TextSelectionReadResult.Unsupported;
    }

    private static TextSelectionReadResult ReadVerifiedRange(TextPatternRange range, bool inspectWord)
    {
        var text = range.GetText(-1);
        var result = TextSelectionReadResult.Verified(text);
        if (!string.IsNullOrEmpty(text))
            return result;
        if (range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) != 0)
            return TextSelectionReadResult.Unsupported;

        result = result with { IsConfirmedCaret = true };
        if (!inspectWord) return result;
        // Windows word navigation can split a mistyped Russian word at an
        // English OEM key (e.g. the apostrophe in "gjl'..."). Inspect bounded
        // neighbours independently of the provider's definition of TextUnit.Word.
        var left = range.Clone();
        var right = range.Clone();
        left.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -257);
        right.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, 257);
        return WithCaretWord(result, left.GetText(-1), right.GetText(-1));
    }

    internal static TextSelectionReadResult WithCaretWord(TextSelectionReadResult result, string left, string right)
    {
        static bool Part(char c) => char.IsLetterOrDigit(c) || c is '\'' or '’' or '-' or '_';
        var context = string.Concat(left, right);
        bool At(int i) => Part(context[i]) ||
            (context[i] is ',' or '.' or ';' or '[' or ']' or '`' &&
             i > 0 && i + 1 < context.Length &&
             char.IsAsciiLetter(context[i - 1]) && char.IsAsciiLetter(context[i + 1]));
        int start = left.Length, end = start;
        while (start > 0 && At(start - 1)) start--;
        while (end < context.Length && At(end)) end++;
        if (end - start is 0 or > 256) return result;
        var token = context[start..end];
        return char.IsLetterOrDigit(token[0]) && char.IsLetterOrDigit(token[^1])
            ? result with { WordAroundCaret = token, CaretAtWordEnd = end == left.Length,
                CharactersToWordEnd = end - left.Length }
            : result;
    }

    internal static bool IsWritableNativeEditStyle(long style) =>
        (style & (Win32.ES_PASSWORD | Win32.ES_READONLY)) == 0;

    private void LogSupportDiagnostic(string outcome, string reason, string? details = null)
    {
        if (_settingsService?.Current.LoggingEnabled != true)
            return;

        var suffix = string.IsNullOrWhiteSpace(details) ? string.Empty : $"; {details}";
        _logger.LogInfo(
            $"SupportDiagnostic: Phase=target-probe; Outcome={outcome}; " +
            $"Reason={reason}{suffix}.");
    }

    private static void LogAutomationDiagnostic(
        ILoggerService? logger,
        Func<bool>? diagnosticsEnabled,
        string details)
    {
        if (logger == null || diagnosticsEnabled?.Invoke() != true)
            return;

        logger.LogInfo($"SupportDiagnostic: Phase=uia-metadata; {details}.");
    }

    private static string WindowClass(nint window)
    {
        if (window == 0)
            return "unavailable";

        var className = new StringBuilder(256);
        return Win32.GetClassName(window, className, className.Capacity) == 0
            ? "unavailable"
            : className.ToString();
    }

    private static string DiagnosticValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "unavailable";

        return new string(value
            .Take(128)
            .Select(character =>
                char.IsLetterOrDigit(character) || character is ' ' or '.' or '-' or '_' or '(' or ')'
                    ? character
                    : '_')
            .ToArray());
    }

    public void Dispose()
    {
        _disposed = true;
        // Do not dispose the gate: a timed-out provider may still complete and
        // release it from its continuation.
    }
}
