using LayoutFix.Core.Services;

namespace LayoutFix.Tests;

public class TranslationGlossaryHelperTests
{
    [Fact]
    public void ProtectAndRestore_UsesLongestMatchCaseInsensitiveAndPreservesTargetCase()
    {
        var glossary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Layout"] = "Макет",
            ["LayoutFix Pro"] = "LayoutFix Про"
        };

        var protection = TranslationGlossaryHelper.Protect(
            "Use layoutfix pro and another layout feature.",
            glossary);

        Assert.True(protection.HasReplacements);
        Assert.DoesNotContain("layoutfix pro", protection.ProtectedText, StringComparison.OrdinalIgnoreCase);

        var restored = protection.Restore(
            protection.ProtectedText
                .Replace("Use ", "Используйте ")
                .Replace("and another ", "и другую функцию "));

        Assert.Equal("Используйте LayoutFix Про и другую функцию Макет feature.", restored);
    }

    [Fact]
    public void Restore_HandlesWhitespaceInsertedInsidePlaceholderByTranslator()
    {
        var glossary = new Dictionary<string, string>
        {
            ["Pull Request"] = "Пуль-реквест"
        };

        var protection = TranslationGlossaryHelper.Protect("Open Pull Request now", glossary);
        var simulatedOutput = protection.ProtectedText
            .Replace("{LF_GLOSS_0000}", "{ lf_gloss_0000 }")
            .Replace("Open", "Откройте")
            .Replace("now", "сейчас");

        var restored = protection.Restore(simulatedOutput);

        Assert.Equal("Откройте Пуль-реквест сейчас", restored);
    }

    [Fact]
    public void Protect_EmptyOrNonMatchingGlossaryReturnsUnchangedText()
    {
        var identity = TranslationGlossaryHelper.Protect("Hello world", new Dictionary<string, string>());
        Assert.False(identity.HasReplacements);
        Assert.Equal("Hello world", identity.ProtectedText);
        Assert.Equal("Привет мир", identity.Restore("Привет мир"));
    }
}
