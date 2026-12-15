using System.Threading.Tasks;
using System.Threading;

namespace LayoutFix.Core.Interfaces;

public interface IOfflineTranslationService
{
    Task<string> TranslateAsync(
        string text,
        string targetLanguageCode,
        string sourceLanguageCode = "auto",
        CancellationToken cancellationToken = default);
    Task<string> ProofreadAsync(
        string text,
        string languageCode = "auto",
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Offline proofreading is not supported by this provider.");
    bool IsModelAvailable();
}
