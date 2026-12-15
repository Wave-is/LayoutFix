using System;
using LayoutFix.Core.Services;

namespace LayoutFix.Tests;

public sealed class SessionStatsServiceTests
{
    [Fact]
    public void CountersAndPauseWindow_TrackAndExpireCleanly()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-15T12:00:00Z"));
        var stats = new SessionStatsService(clock);

        Assert.False(stats.IsAutoCorrectionPaused);
        Assert.Equal(0, stats.TotalFixesCount);

        stats.RecordAutoCorrection();
        stats.RecordManualCorrection();
        stats.RecordTranslation();
        stats.RecordCapsLockFix();

        Assert.Equal(1, stats.AutoCorrectionsCount);
        Assert.Equal(1, stats.ManualCorrectionsCount);
        Assert.Equal(1, stats.TranslationsCount);
        Assert.Equal(1, stats.CapsLockFixesCount);
        Assert.Equal(3, stats.TotalFixesCount);

        stats.PauseFor(TimeSpan.FromMinutes(15));
        Assert.True(stats.IsAutoCorrectionPaused);
        Assert.Equal(TimeSpan.FromMinutes(15), stats.RemainingPause);

        clock.Advance(TimeSpan.FromMinutes(14));
        Assert.True(stats.IsAutoCorrectionPaused);

        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.False(stats.IsAutoCorrectionPaused);
        Assert.Null(stats.RemainingPause);

        stats.PauseFor(TimeSpan.FromHours(1));
        Assert.True(stats.IsAutoCorrectionPaused);
        stats.Resume();
        Assert.False(stats.IsAutoCorrectionPaused);
    }

    private sealed class FakeTimeProvider(DateTimeOffset startUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = startUtc;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan delta) => _utcNow += delta;
    }
}
