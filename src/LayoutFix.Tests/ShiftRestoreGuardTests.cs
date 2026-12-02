using LayoutFix.Infrastructure.Hooks;

namespace LayoutFix.Tests;

public class ShiftRestoreGuardTests
{
    [Theory]
    [InlineData(0xA0)]
    [InlineData(0xA1)]
    public void ReleaseBeforeQueuedRestoreBlocksIt(int key)
    {
        var state = new ShiftRestoreGuard();
        state.Observe(key, true);
        Assert.False(state.ShouldBlockRestore(key));
        state.Observe(key, false);
        Assert.True(state.ShouldBlockRestore(key));
        state.Observe(key, true);
        Assert.False(state.ShouldBlockRestore(key));
    }

    [Fact]
    public void ReleaseOfOneSideDoesNotReleaseOtherSide()
    {
        var state = new ShiftRestoreGuard();
        state.Seed(true, true);
        state.Observe(0xA1, false);
        Assert.True(state.ShouldBlockRestore(0xA1));
        Assert.False(state.ShouldBlockRestore(0xA0));
        Assert.False(state.ShouldBlockRestore(0x11));
    }
}
