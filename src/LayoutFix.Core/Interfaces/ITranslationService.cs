using System.Threading.Tasks;
using System.Threading;

namespace LayoutFix.Core.Interfaces;

public interface ITranslationService
{
    Task<string> TranslateAsync(
        string text,
        string targetLanguage,
        string sourceLanguage = "auto",
        CancellationToken cancellationToken = default);

    Task<string> ProofreadAsync(
        string text,
        string languageCode = "auto",
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            "Proofreading requires an offline model or an OpenAI-compatible provider.");
}
