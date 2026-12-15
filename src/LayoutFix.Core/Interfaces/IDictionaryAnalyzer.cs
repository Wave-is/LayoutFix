using System.Collections.Generic;
using LayoutFix.Core.Models;

namespace LayoutFix.Core.Interfaces;

public interface IDictionaryAnalyzer
{
    bool IsGibberish(string word, string currentLayout);
    bool TryGetCorrection(
        string word,
        string currentLayout,
        out LayoutCorrectionSuggestion suggestion);
    bool TryGetCorrection(
        string word,
        string currentLayout,
        IReadOnlyList<string>? recentContextLanguages,
        out LayoutCorrectionSuggestion suggestion) =>
        TryGetCorrection(word, currentLayout, out suggestion);
    bool IsKnownWord(string word, string layoutCode) => false;
}
