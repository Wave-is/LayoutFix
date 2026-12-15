using System;
using System.Globalization;
using System.Text;

namespace LayoutFix.Core.Services;

public static class SnippetTemplateExpander
{
    public const int MaximumClipboardSnippetLength = 512;

    public static bool RequiresClipboard(string? template) =>
        !string.IsNullOrEmpty(template) &&
        template.Contains("{clipboard}", StringComparison.OrdinalIgnoreCase);

    public static bool ContainsTemplateSyntax(string? template)
    {
        if (string.IsNullOrEmpty(template))
            return false;

        return template.Contains("\\n", StringComparison.Ordinal) ||
               template.Contains('\n') ||
               template.Contains('\r') ||
               template.Contains("{date}", StringComparison.OrdinalIgnoreCase) ||
               template.Contains("{time}", StringComparison.OrdinalIgnoreCase) ||
               template.Contains("{datetime}", StringComparison.OrdinalIgnoreCase) ||
               RequiresClipboard(template);
    }

    public static string Expand(string template, DateTimeOffset now, string? clipboardText = null)
    {
        if (string.IsNullOrEmpty(template))
            return string.Empty;

        var expanded = template
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal)
            .Replace("\\r\\n", "\n", StringComparison.Ordinal)
            .Replace("\\n", "\n", StringComparison.Ordinal);

        expanded = expanded.Replace(
            "{datetime}",
            now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            StringComparison.OrdinalIgnoreCase);
        expanded = expanded.Replace(
            "{date}",
            now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            StringComparison.OrdinalIgnoreCase);
        expanded = expanded.Replace(
            "{time}",
            now.ToString("HH:mm", CultureInfo.InvariantCulture),
            StringComparison.OrdinalIgnoreCase);

        if (RequiresClipboard(expanded))
        {
            expanded = expanded.Replace(
                "{clipboard}",
                SanitizeClipboardText(clipboardText),
                StringComparison.OrdinalIgnoreCase);
        }

        return expanded;
    }

    private static string SanitizeClipboardText(string? clipboardText)
    {
        if (string.IsNullOrEmpty(clipboardText))
            return string.Empty;

        var builder = new StringBuilder(Math.Min(clipboardText.Length, MaximumClipboardSnippetLength));
        for (var i = 0; i < clipboardText.Length && builder.Length < MaximumClipboardSnippetLength; i++)
        {
            var ch = clipboardText[i];
            if (ch == '\r')
            {
                builder.Append('\n');
                if (i + 1 < clipboardText.Length && clipboardText[i + 1] == '\n')
                    i++;
                continue;
            }

            if (ch == '\n' || ch == '\t' || !char.IsControl(ch))
                builder.Append(ch);
        }

        return builder.ToString();
    }
}
