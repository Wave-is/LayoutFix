using System.Threading.Tasks;

namespace LayoutFix.Core.Interfaces;

public interface IInputInjector
{
    /// <summary>
    /// If supported, enqueues backspaces, replacement text, and the trigger text
    /// as a single ordered OS input batch.
    /// </summary>
    Task<bool> TryReplaceWordAndTriggerAsync(int deletionCount, string replacement, string triggerText) =>
        Task.FromResult(false);
    Task SendKeyCombinationAsync(bool ctrl, bool alt, bool shift, string key);
    async Task MoveCaretRightAsync(int count)
    {
        for (int i = 0; i < count; i++)
            await SendKeyCombinationAsync(false, false, false, "right");
    }
    Task SendBackspacesAsync(int count);
    Task SendTextAsync(string text);
    Task SelectWordLeftAsync();
    Task WaitForModifiersReleaseAsync(int timeoutMs = 2000);
    bool IsCapsLockOn() => false;
    Task TurnOffCapsLockAsync() => Task.CompletedTask;
}
