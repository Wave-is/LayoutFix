using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LayoutFix.Core.Services;

public static class TranslationGlossaryHelper
{
    public sealed class GlossaryProtection
    {
        private readonly List<(string Placeholder, string TargetValue)> _entries;

        internal GlossaryProtection(string protectedText, List<(string Placeholder, string TargetValue)> entries)
        {
            ProtectedText = protectedText;
            _entries = entries;
        }

        public string ProtectedText { get; }
        public bool HasReplacements => _entries.Count > 0;

        public string Restore(string translatedText)
        {
            if (string.IsNullOrEmpty(translatedText) || _entries.Count == 0)
                return translatedText;

            var result = translatedText;
            foreach (var (placeholder, targetValue) in _entries)
            {
                if (result.Contains(placeholder, StringComparison.Ordinal))
                {
                    result = result.Replace(placeholder, targetValue, StringComparison.Ordinal);
                    continue;
                }

                // Some neural translators introduce spaces inside or change case of tokens.
                var id = placeholder.Trim('{', '}');
                var flexiblePattern = @"\s*\{\s*" + Regex.Escape(id) + @"\s*\}\s*";
                var match = Regex.Match(result, flexiblePattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (match.Success)
                {
                    var leadingSpace = match.Value.StartsWith(' ') ? " " : string.Empty;
                    var trailingSpace = match.Value.EndsWith(' ') ? " " : string.Empty;
                    result = result[..match.Index] + leadingSpace + targetValue + trailingSpace + result[(match.Index + match.Length)..];
                }
            }

            return result;
        }
    }

    public static GlossaryProtection Protect(string text, IReadOnlyDictionary<string, string>? glossary)
    {
        if (string.IsNullOrWhiteSpace(text) || glossary == null || glossary.Count == 0)
            return new GlossaryProtection(text, []);

        var orderedPairs = glossary
            .Where(pair => !string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrEmpty(pair.Value))
            .Select(pair => (Key: pair.Key.Trim(), Value: pair.Value))
            .OrderByDescending(pair => pair.Key.Length)
            .ToArray();

        if (orderedPairs.Length == 0)
            return new GlossaryProtection(text, []);

        var current = text;
        var entries = new List<(string Placeholder, string TargetValue)>();
        var placeholderIndex = 0;

        foreach (var (key, value) in orderedPairs)
        {
            var pattern = @"(?<![\p{L}\p{N}_])" + Regex.Escape(key) + @"(?![\p{L}\p{N}_])";
            if (!Regex.IsMatch(current, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                continue;

            string placeholder;
            do
            {
                placeholder = $"{{LF_GLOSS_{placeholderIndex++:D4}}}";
            }
            while (current.Contains(placeholder, StringComparison.Ordinal) ||
                   text.Contains(placeholder, StringComparison.Ordinal));

            var replaced = Regex.Replace(
                current,
                pattern,
                placeholder,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            if (!string.Equals(replaced, current, StringComparison.Ordinal))
            {
                current = replaced;
                entries.Add((placeholder, value));
            }
        }

        return new GlossaryProtection(current, entries);
    }
}
