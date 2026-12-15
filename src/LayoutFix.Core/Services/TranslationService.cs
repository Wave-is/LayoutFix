using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LayoutFix.Core.Interfaces;

namespace LayoutFix.Core.Services;

public sealed class TranslationService : ITranslationService, IDisposable
{
    private const int MaximumInputLength = 10_000;
    private static readonly Uri GoogleEndpoint = new(
        "https://translation.googleapis.com/language/translate/v2");
    private static readonly Uri DeepLFreeEndpoint = new(
        "https://api-free.deepl.com/v2/translate");
    private static readonly Uri DeepLProEndpoint = new(
        "https://api.deepl.com/v2/translate");
    private static readonly Uri DefaultLibreTranslateEndpoint = new(
        "http://127.0.0.1:5000/translate");
    private static readonly Uri DefaultOpenAiCompatibleEndpoint = new(
        "http://127.0.0.1:11434/v1/chat/completions");

    private readonly HttpClient _httpClient;
    private readonly ITranslationCredentialStore _credentials;
    private readonly ISettingsService? _settings;
    private readonly bool _ownsHttpClient;

    public TranslationService(ITranslationCredentialStore credentials)
        : this(CreateHttpClient(), credentials, null, ownsHttpClient: true)
    {
    }

    public TranslationService(
        ITranslationCredentialStore credentials,
        ISettingsService settings)
        : this(CreateHttpClient(), credentials, settings, ownsHttpClient: true)
    {
    }

    public TranslationService(HttpClient httpClient, ITranslationCredentialStore credentials)
        : this(httpClient, credentials, null, ownsHttpClient: false)
    {
    }

    public TranslationService(
        HttpClient httpClient,
        ITranslationCredentialStore credentials,
        ISettingsService? settings)
        : this(httpClient, credentials, settings, ownsHttpClient: false)
    {
    }

    private TranslationService(
        HttpClient httpClient,
        ITranslationCredentialStore credentials,
        ISettingsService? settings,
        bool ownsHttpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
        _settings = settings;
        _ownsHttpClient = ownsHttpClient;
    }

    public async Task<string> TranslateAsync(
        string text,
        string targetLanguage,
        string sourceLanguage = "auto",
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        if (text.Length > MaximumInputLength)
            throw new ArgumentException($"Translation input exceeds {MaximumInputLength} characters.", nameof(text));
        if (string.IsNullOrWhiteSpace(targetLanguage))
            throw new ArgumentException("Target language is required.", nameof(targetLanguage));

        var currentSettings = _settings?.Current;
        var provider = (currentSettings?.OnlineTranslationProvider ?? "google").Trim().ToLowerInvariant();
        var glossary = TranslationGlossaryHelper.Protect(text, currentSettings?.TranslationGlossary);
        var protectedInput = glossary.ProtectedText;

        var rawTranslated = provider switch
        {
            "deepl" => await TranslateDeepLAsync(protectedInput, targetLanguage, sourceLanguage, cancellationToken),
            "libretranslate" => await TranslateLibreTranslateAsync(
                protectedInput,
                targetLanguage,
                sourceLanguage,
                currentSettings?.CustomTranslationEndpoint,
                cancellationToken),
            "openai-compatible" => await TranslateOpenAiCompatibleAsync(
                protectedInput,
                targetLanguage,
                sourceLanguage,
                currentSettings?.CustomTranslationEndpoint,
                currentSettings?.CustomTranslationModel,
                cancellationToken),
            _ => await TranslateGoogleAsync(protectedInput, targetLanguage, sourceLanguage, cancellationToken)
        };

        return glossary.Restore(rawTranslated).Trim();
    }

    public async Task<string> ProofreadAsync(
        string text,
        string languageCode = "auto",
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        if (text.Length > MaximumInputLength)
            throw new ArgumentException($"Translation input exceeds {MaximumInputLength} characters.", nameof(text));

        var currentSettings = _settings?.Current;
        var provider = (currentSettings?.OnlineTranslationProvider ?? "google").Trim().ToLowerInvariant();
        if (!string.Equals(provider, "openai-compatible", StringComparison.Ordinal))
        {
            throw new NotSupportedException(
                "Proofreading is only supported by the local offline model or the OpenAI-compatible provider.");
        }

        var endpoint = ResolveEndpoint(
            currentSettings?.CustomTranslationEndpoint,
            DefaultOpenAiCompatibleEndpoint,
            appendChatPathIfMissing: true);
        var model = string.IsNullOrWhiteSpace(currentSettings?.CustomTranslationModel)
            ? "qwen2.5:3b"
            : currentSettings.CustomTranslationModel.Trim();

        var systemPrompt =
            "You are a precise proofreading engine. Fix spelling, grammar, and punctuation errors in the user's text while keeping its exact language, meaning, formatting, code spans, URLs, and placeholders unchanged. Return only the corrected text without explanations or markdown wrappers.";
        var userPrompt = string.IsNullOrWhiteSpace(languageCode) || languageCode.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? text
            : $"Language: {languageCode}\n\n{text}";

        return await SendOpenAiCompatibleChatAsync(
            endpoint,
            model,
            systemPrompt,
            userPrompt,
            cancellationToken);
    }

    private async Task<string> TranslateGoogleAsync(
        string text,
        string targetLanguage,
        string sourceLanguage,
        CancellationToken cancellationToken)
    {
        var apiKey = _credentials.ReadApiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("A Google Cloud Translation API key is not configured.");

        var body = new Dictionary<string, string>
        {
            ["q"] = text,
            ["target"] = targetLanguage,
            ["format"] = "text"
        };
        if (!string.IsNullOrWhiteSpace(sourceLanguage) && sourceLanguage != "auto")
            body["source"] = sourceLanguage;

        using var request = new HttpRequestMessage(HttpMethod.Post, GoogleEndpoint)
        {
            Content = JsonContent.Create(body)
        };
        // Google recommends the header over the query parameter so the secret is
        // not exposed in URLs, proxy logs, or exception diagnostics.
        request.Headers.Add("x-goog-api-key", apiKey);

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (!document.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("translations", out var translations) ||
            translations.ValueKind != JsonValueKind.Array ||
            translations.GetArrayLength() == 0 ||
            !translations[0].TryGetProperty("translatedText", out var translatedText) ||
            translatedText.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException("Translation provider returned an unexpected response.");
        }

        var translated = System.Net.WebUtility.HtmlDecode(translatedText.GetString() ?? string.Empty).Trim();
        return translated.Length > 0
            ? translated
            : throw new InvalidDataException("Translation provider returned an empty translation.");
    }

    private async Task<string> TranslateDeepLAsync(
        string text,
        string targetLanguage,
        string sourceLanguage,
        CancellationToken cancellationToken)
    {
        var apiKey = _credentials.ReadApiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("A DeepL API key is not configured.");

        var endpoint = apiKey.TrimEnd().EndsWith(":fx", StringComparison.OrdinalIgnoreCase)
            ? DeepLFreeEndpoint
            : DeepLProEndpoint;

        var payload = new Dictionary<string, object>
        {
            ["text"] = new[] { text },
            ["target_lang"] = MapDeepLTarget(targetLanguage)
        };
        if (!string.IsNullOrWhiteSpace(sourceLanguage) &&
            !sourceLanguage.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            payload["source_lang"] = MapDeepLSource(sourceLanguage);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.TryAddWithoutValidation("Authorization", $"DeepL-Auth-Key {apiKey.Trim()}");

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (!document.RootElement.TryGetProperty("translations", out var translations) ||
            translations.ValueKind != JsonValueKind.Array ||
            translations.GetArrayLength() == 0 ||
            !translations[0].TryGetProperty("text", out var translatedText) ||
            translatedText.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException("DeepL returned an unexpected response.");
        }

        var translated = (translatedText.GetString() ?? string.Empty).Trim();
        return translated.Length > 0
            ? translated
            : throw new InvalidDataException("DeepL returned an empty translation.");
    }

    private async Task<string> TranslateLibreTranslateAsync(
        string text,
        string targetLanguage,
        string sourceLanguage,
        string? customEndpoint,
        CancellationToken cancellationToken)
    {
        var endpoint = ResolveEndpoint(
            customEndpoint,
            DefaultLibreTranslateEndpoint,
            appendChatPathIfMissing: false,
            defaultSuffixPath: "/translate");

        var payload = new Dictionary<string, string>
        {
            ["q"] = text,
            ["source"] = string.IsNullOrWhiteSpace(sourceLanguage) ? "auto" : sourceLanguage,
            ["target"] = targetLanguage,
            ["format"] = "text"
        };

        var apiKey = _credentials.ReadApiKey();
        if (!string.IsNullOrWhiteSpace(apiKey))
            payload["api_key"] = apiKey.Trim();

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(payload)
        };

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (!document.RootElement.TryGetProperty("translatedText", out var translatedText) ||
            translatedText.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException("LibreTranslate returned an unexpected response.");
        }

        var translated = (translatedText.GetString() ?? string.Empty).Trim();
        return translated.Length > 0
            ? translated
            : throw new InvalidDataException("LibreTranslate returned an empty translation.");
    }

    private Task<string> TranslateOpenAiCompatibleAsync(
        string text,
        string targetLanguage,
        string sourceLanguage,
        string? customEndpoint,
        string? customModel,
        CancellationToken cancellationToken)
    {
        var endpoint = ResolveEndpoint(
            customEndpoint,
            DefaultOpenAiCompatibleEndpoint,
            appendChatPathIfMissing: true);
        var model = string.IsNullOrWhiteSpace(customModel)
            ? "qwen2.5:3b"
            : customModel.Trim();

        var sourcePart = string.IsNullOrWhiteSpace(sourceLanguage) || sourceLanguage.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? "the detected source language"
            : sourceLanguage;
        var systemPrompt =
            "You are a precise translation engine. Return only the translated text with no explanations, quotes, or labels. Preserve all placeholders like {LF_GLOSS_0000}, formatting, and line breaks exactly.";
        var userPrompt = $"Translate from {sourcePart} to {targetLanguage}:\n\n{text}";

        return SendOpenAiCompatibleChatAsync(endpoint, model, systemPrompt, userPrompt, cancellationToken);
    }

    private async Task<string> SendOpenAiCompatibleChatAsync(
        Uri endpoint,
        string model,
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken)
    {
        var payload = new
        {
            model,
            temperature = 0.0,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(payload)
        };

        var apiKey = _credentials.ReadApiKey();
        if (!string.IsNullOrWhiteSpace(apiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (!document.RootElement.TryGetProperty("choices", out var choices) ||
            choices.ValueKind != JsonValueKind.Array ||
            choices.GetArrayLength() == 0 ||
            !choices[0].TryGetProperty("message", out var message) ||
            !message.TryGetProperty("content", out var content) ||
            content.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException("OpenAI-compatible endpoint returned an unexpected response.");
        }

        var result = (content.GetString() ?? string.Empty).Trim();
        return result.Length > 0
            ? result
            : throw new InvalidDataException("OpenAI-compatible endpoint returned an empty response.");
    }

    internal static Uri ResolveEndpoint(
        string? configuredEndpoint,
        Uri fallback,
        bool appendChatPathIfMissing,
        string? defaultSuffixPath = null)
    {
        if (string.IsNullOrWhiteSpace(configuredEndpoint))
            return fallback;

        if (!Uri.TryCreate(configuredEndpoint.Trim(), UriKind.Absolute, out var parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("Custom translation endpoint must be an absolute HTTP or HTTPS URL.");
        }

        if (appendChatPathIfMissing &&
            !parsed.AbsolutePath.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            var baseUri = parsed.ToString().TrimEnd('/');
            var suffix = baseUri.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
                ? "/chat/completions"
                : "/v1/chat/completions";
            return new Uri(baseUri + suffix);
        }

        if (!string.IsNullOrEmpty(defaultSuffixPath) &&
            (string.IsNullOrEmpty(parsed.AbsolutePath) || parsed.AbsolutePath == "/"))
        {
            return new Uri(parsed.ToString().TrimEnd('/') + defaultSuffixPath);
        }

        return parsed;
    }

    private static string MapDeepLTarget(string languageCode) => languageCode.Trim().ToLowerInvariant() switch
    {
        "zh-cn" or "zh-hans" => "ZH-HANS",
        "zh-tw" or "zh-hant" => "ZH-HANT",
        "pt" => "PT-PT",
        "pt-br" => "PT-BR",
        var code => code.ToUpperInvariant()
    };

    private static string MapDeepLSource(string languageCode)
    {
        var trimmed = languageCode.Trim().ToUpperInvariant();
        var dash = trimmed.IndexOf('-');
        return dash > 0 ? trimmed[..dash] : trimmed;
    }

    private static HttpClient CreateHttpClient() => new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    public void Dispose()
    {
        if (_ownsHttpClient)
            _httpClient.Dispose();
    }
}
