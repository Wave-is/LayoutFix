using System.Net;
using System.Net.Http;
using System.Text.Json;
using LayoutFix.Core.Interfaces;
using LayoutFix.Core.Services;

namespace LayoutFix.Tests;

public class TranslationServiceTests
{
    [Fact]
    public async Task Translate_UsesOfficialGoogleCloudContractAndKeepsKeyOutOfUrl()
    {
        var handler = new RecordingHandler(
            HttpStatusCode.OK,
            "{\"data\":{\"translations\":[{\"translatedText\":\"Hello &amp; welcome\"}]}}");
        var service = new TranslationService(
            new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(2) },
            new StaticCredentialStore("secret-api-key"));

        var result = await service.TranslateAsync("Привет мир", "en", "ru");

        Assert.Equal("Hello & welcome", result);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("https://translation.googleapis.com/language/translate/v2", handler.RequestUri?.ToString());
        Assert.Equal("secret-api-key", handler.ApiKeyHeader);
        Assert.DoesNotContain("secret-api-key", handler.RequestUri?.ToString(), StringComparison.Ordinal);
        using var body = JsonDocument.Parse(handler.RequestBody);
        Assert.Equal("Привет мир", body.RootElement.GetProperty("q").GetString());
        Assert.Equal("en", body.RootElement.GetProperty("target").GetString());
        Assert.Equal("ru", body.RootElement.GetProperty("source").GetString());
        Assert.Equal("text", body.RootElement.GetProperty("format").GetString());
    }

    [Fact]
    public async Task Translate_ThrowsForProviderFailureInsteadOfReturningErrorAsText()
    {
        var service = new TranslationService(new HttpClient(
            new RecordingHandler(HttpStatusCode.ServiceUnavailable, "unavailable")),
            new StaticCredentialStore("key"));

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            service.TranslateAsync("hello", "uk"));
    }

    [Fact]
    public async Task Translate_RejectsOversizedInputBeforeNetworkCall()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, "{}");
        var service = new TranslationService(new HttpClient(handler), new StaticCredentialStore("key"));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TranslateAsync(new string('a', 10_001), "en"));
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task Translate_RequiresCredentialBeforeNetworkCall()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, "{}");
        var service = new TranslationService(new HttpClient(handler), new StaticCredentialStore(null));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.TranslateAsync("hello", "uk"));

        Assert.Equal(0, handler.CallCount);
    }

    [Theory]
    [InlineData("secret-key:fx", "https://api-free.deepl.com/v2/translate")]
    [InlineData("secret-pro-key", "https://api.deepl.com/v2/translate")]
    public async Task Translate_DeepLSelectsFreeOrProEndpointAndSendsAuthHeader(
        string key,
        string expectedEndpoint)
    {
        var handler = new RecordingHandler(
            HttpStatusCode.OK,
            "{\"translations\":[{\"text\":\"Привіт\"}]}");
        var settings = new StaticSettingsService(new LayoutFix.Core.Models.AppSettings
        {
            OnlineTranslationProvider = "deepl"
        });
        var service = new TranslationService(
            new HttpClient(handler),
            new StaticCredentialStore(key),
            settings);

        var translated = await service.TranslateAsync("Hello", "uk", "en");

        Assert.Equal("Привіт", translated);
        Assert.Equal(expectedEndpoint, handler.RequestUri?.ToString());
        Assert.Equal($"DeepL-Auth-Key {key}", handler.AuthorizationHeader);
        using var body = JsonDocument.Parse(handler.RequestBody);
        Assert.Equal("UK", body.RootElement.GetProperty("target_lang").GetString());
        Assert.Equal("EN", body.RootElement.GetProperty("source_lang").GetString());
    }

    [Fact]
    public async Task Translate_LibreTranslateUsesCustomEndpointAndAppliesGlossary()
    {
        var handler = new EchoOrFixedHandler(body =>
        {
            using var doc = JsonDocument.Parse(body);
            var q = doc.RootElement.GetProperty("q").GetString()!;
            return JsonSerializer.Serialize(new { translatedText = q.Replace("Use", "Используйте") });
        });
        var settings = new StaticSettingsService(new LayoutFix.Core.Models.AppSettings
        {
            OnlineTranslationProvider = "libretranslate",
            CustomTranslationEndpoint = "http://localhost:5000",
            TranslationGlossary = new Dictionary<string, string> { ["LayoutFix"] = "ЛейаутФикс" }
        });
        var service = new TranslationService(
            new HttpClient(handler),
            new StaticCredentialStore(null),
            settings);

        var translated = await service.TranslateAsync("Use LayoutFix", "ru", "en");

        Assert.Equal("Используйте ЛейаутФикс", translated);
        Assert.Equal("http://localhost:5000/translate", handler.LastUri?.ToString());
    }

    [Fact]
    public async Task OpenAiCompatible_TranslatesAndProofreadsWithoutRequiringApiKeyForLocalhost()
    {
        var handler = new RecordingHandler(
            HttpStatusCode.OK,
            "{\"choices\":[{\"message\":{\"content\":\"Fixed grammar sentence.\"}}]}");
        var settings = new StaticSettingsService(new LayoutFix.Core.Models.AppSettings
        {
            OnlineTranslationProvider = "openai-compatible",
            CustomTranslationEndpoint = "http://127.0.0.1:11434",
            CustomTranslationModel = "qwen2.5:3b"
        });
        var service = new TranslationService(
            new HttpClient(handler),
            new StaticCredentialStore(null),
            settings);

        var proofread = await service.ProofreadAsync("Fixed grammer sentence.", "en");

        Assert.Equal("Fixed grammar sentence.", proofread);
        Assert.Equal("http://127.0.0.1:11434/v1/chat/completions", handler.RequestUri?.ToString());
        Assert.Null(handler.AuthorizationHeader);
        using var body = JsonDocument.Parse(handler.RequestBody);
        Assert.Equal("qwen2.5:3b", body.RootElement.GetProperty("model").GetString());
    }

    [Fact]
    public async Task Proofread_RejectsGoogleProviderWithoutNetworkCall()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, "{}");
        var settings = new StaticSettingsService(new LayoutFix.Core.Models.AppSettings
        {
            OnlineTranslationProvider = "google"
        });
        var service = new TranslationService(
            new HttpClient(handler),
            new StaticCredentialStore("key"),
            settings);

        await Assert.ThrowsAsync<NotSupportedException>(() => service.ProofreadAsync("Text"));
        Assert.Equal(0, handler.CallCount);
    }

    private sealed class EchoOrFixedHandler(Func<string, string> responder) : HttpMessageHandler
    {
        public Uri? LastUri { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responder(body))
            };
        }
    }

    private sealed class RecordingHandler(HttpStatusCode statusCode, string responseBody) : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public string RequestBody { get; private set; } = string.Empty;
        public HttpMethod? Method { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string? ApiKeyHeader { get; private set; }
        public string? AuthorizationHeader { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            Method = request.Method;
            RequestUri = request.RequestUri;
            ApiKeyHeader = request.Headers.TryGetValues("x-goog-api-key", out var values)
                ? values.SingleOrDefault()
                : null;
            AuthorizationHeader = request.Headers.TryGetValues("Authorization", out var authValues)
                ? authValues.SingleOrDefault()
                : null;
            RequestBody = request.Content == null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(responseBody)
            };
        }
    }

    private sealed class StaticSettingsService(LayoutFix.Core.Models.AppSettings current) : ISettingsService
    {
        public LayoutFix.Core.Models.AppSettings Current { get; private set; } = current;
        public LayoutFix.Core.Models.AppSettings Load() => Current;
        public void Save(LayoutFix.Core.Models.AppSettings settings) => Current = settings;
    }

    private sealed class StaticCredentialStore(string? apiKey) : ITranslationCredentialStore
    {
        public bool HasApiKey => !string.IsNullOrWhiteSpace(apiKey);
        public string? ReadApiKey() => apiKey;
        public void SaveApiKey(string? value) => throw new NotSupportedException();
    }
}
