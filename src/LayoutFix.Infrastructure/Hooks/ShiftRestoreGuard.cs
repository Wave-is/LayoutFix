namespace LayoutFix.Infrastructure.Hooks;

// Updated only by the hook's ordered external events, never by our injected input.
internal sealed class ShiftRestoreGuard
{
    private bool _left;
    private bool _right;
    internal void Seed(bool left, bool right) { _left = left; _right = right; }
    internal void Observe(int key, bool down)
    {
        if (key == 0xA0) _left = down;
        if (key == 0xA1) _right = down;
    }
    internal bool ShouldBlockRestore(int key) => key == 0xA0 ? !_left : key == 0xA1 && !_right;
}
