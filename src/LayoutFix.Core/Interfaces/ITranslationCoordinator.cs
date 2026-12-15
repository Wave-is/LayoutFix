using LayoutFix.Core.Models;

namespace LayoutFix.Core.Interfaces;

public interface ITranslationCoordinator : IDisposable
{
    ValueTask<bool> QueueTranslationAsync(
        TextSelection selection,
        string targetLanguage,
        string sourceLanguage = "auto",
        CancellationToken cancellationToken = default);

    ValueTask<bool> QueueProofreadAsync(
        TextSelection selection,
        string languageCode = "auto",
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(false);
}
