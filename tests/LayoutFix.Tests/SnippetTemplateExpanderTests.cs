using LayoutFix.Core.Services;

namespace LayoutFix.Tests;

public class SnippetTemplateExpanderTests
{
    [Fact]
    public void RequiresClipboard_DetectsCaseInsensitivePlaceholder()
    {
        Assert.True(SnippetTemplateExpander.RequiresClipboard("See {clipboard}"));
        Assert.True(SnippetTemplateExpander.RequiresClipboard("{CLIPBOARD} done"));
        Assert.False(SnippetTemplateExpander.RequiresClipboard("Best regards,\n{date}"));
        Assert.False(SnippetTemplateExpander.RequiresClipboard(null));
    }

    [Fact]
    public void ContainsTemplateSyntax_IdentifiesTemplatesAndNewlines()
    {
        Assert.True(SnippetTemplateExpander.ContainsTemplateSyntax(@"Line1\nLine2"));
        Assert.True(SnippetTemplateExpander.ContainsTemplateSyntax("Line1\nLine2"));
        Assert.True(SnippetTemplateExpander.ContainsTemplateSyntax("Date: {DATE}"));
        Assert.True(SnippetTemplateExpander.ContainsTemplateSyntax("Time: {Time}"));
        Assert.True(SnippetTemplateExpander.ContainsTemplateSyntax("Stamp: {datetime}"));
        Assert.True(SnippetTemplateExpander.ContainsTemplateSyntax("Paste: {clipboard}"));
        Assert.False(SnippetTemplateExpander.ContainsTemplateSyntax("plain replacement"));
    }

    [Fact]
    public void Expand_ReplacesDateTimeNewlinesAndSanitizedClipboard()
    {
        var now = new DateTimeOffset(2026, 12, 15, 9, 42, 0, TimeSpan.FromHours(2));
        var clipboard = "alpha\0\u0007\r\nbeta\t" + new string('x', 600);

        var result = SnippetTemplateExpander.Expand(
            @"Stamp: {datetime}\nD={date} T={time}\nClip={clipboard}",
            now,
            clipboard);

        Assert.Contains("Stamp: 2026-12-15 09:42\n", result, StringComparison.Ordinal);
        Assert.Contains("D=2026-12-15 T=09:42\n", result, StringComparison.Ordinal);
        Assert.DoesNotContain("\0", result, StringComparison.Ordinal);
        Assert.DoesNotContain("\u0007", result, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", result, StringComparison.Ordinal);
        Assert.Contains("Clip=alpha\nbeta\t", result, StringComparison.Ordinal);

        var clipPart = result.Split("Clip=")[1];
        Assert.True(clipPart.Length <= SnippetTemplateExpander.MaximumClipboardSnippetLength);
    }

    [Fact]
    public void Expand_HandlesMissingClipboardAsEmptyString()
    {
        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 0, TimeSpan.Zero);
        var result = SnippetTemplateExpander.Expand("Value=[{clipboard}]", now, null);

        Assert.Equal("Value=[]", result);
    }
}
