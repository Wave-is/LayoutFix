using LayoutFix.UI.Controls;

namespace LayoutFix.Tests;

public sealed class HotkeyBadgeButtonTests
{
    [Theory]
    [InlineData("Scroll", new[] { "Scroll" })]
    [InlineData("Ctrl+Shift+Backspace", new[] { "Ctrl", "Shift", "Backspace" })]
    [InlineData("Ctrl+Alt+`", new[] { "Ctrl", "Alt", "`" })]
    [InlineData("Ctrl++", new[] { "Ctrl", "+" })]
    [InlineData("", new string[0])]
    [InlineData(null, new string[0])]
    public void SplitHotkeyTokens_ParsesExpectedKeyCaps(string? input, string[] expected)
    {
        Assert.Equal(expected, HotkeyBadgeButton.SplitHotkeyTokens(input));
    }
}
