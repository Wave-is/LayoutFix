using System;
using System.Threading;

namespace LayoutFix.Core.Services;

/// <summary>
/// Tracks strictly in-memory, privacy-preserving session counters and temporary
/// automatic-correction pause windows. Zero user text is ever stored.
/// </summary>
public sealed class SessionStatsService
{
    private readonly TimeProvider _timeProvider;
    private readonly object _pauseGate = new();
    private DateTimeOffset? _pausedUntilUtc;
    private int _autoCorrectionsCount;
    private int _manualCorrectionsCount;
    private int _capsLockFixesCount;
    private int _translationsCount;

    public SessionStatsService(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public int AutoCorrectionsCount => Volatile.Read(ref _autoCorrectionsCount);
    public int ManualCorrectionsCount => Volatile.Read(ref _manualCorrectionsCount);
    public int CapsLockFixesCount => Volatile.Read(ref _capsLockFixesCount);
    public int TranslationsCount => Volatile.Read(ref _translationsCount);
    public int TotalFixesCount =>
        AutoCorrectionsCount + ManualCorrectionsCount + TranslationsCount;

    public DateTimeOffset? PausedUntilUtc
    {
        get
        {
            lock (_pauseGate)
            {
                RefreshPauseStateLocked();
                return _pausedUntilUtc;
            }
        }
    }

    public bool IsAutoCorrectionPaused
    {
        get
        {
            lock (_pauseGate)
            {
                RefreshPauseStateLocked();
                return _pausedUntilUtc.HasValue;
            }
        }
    }

    public TimeSpan? RemainingPause
    {
        get
        {
            lock (_pauseGate)
            {
                RefreshPauseStateLocked();
                if (!_pausedUntilUtc.HasValue)
                    return null;

                var remaining = _pausedUntilUtc.Value - _timeProvider.GetUtcNow();
                return remaining > TimeSpan.Zero ? remaining : null;
            }
        }
    }

    public void PauseFor(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            Resume();
            return;
        }

        lock (_pauseGate)
        {
            _pausedUntilUtc = _timeProvider.GetUtcNow() + duration;
        }
    }

    public void Resume()
    {
        lock (_pauseGate)
        {
            _pausedUntilUtc = null;
        }
    }

    public void RecordAutoCorrection() => Interlocked.Increment(ref _autoCorrectionsCount);
    public void RecordManualCorrection() => Interlocked.Increment(ref _manualCorrectionsCount);
    public void RecordCapsLockFix() => Interlocked.Increment(ref _capsLockFixesCount);
    public void RecordTranslation() => Interlocked.Increment(ref _translationsCount);

    private void RefreshPauseStateLocked()
    {
        if (_pausedUntilUtc.HasValue && _pausedUntilUtc.Value <= _timeProvider.GetUtcNow())
            _pausedUntilUtc = null;
    }
}
