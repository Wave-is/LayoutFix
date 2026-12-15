using LayoutFix.Core.Models;
using LayoutFix.Core.Services;

namespace LayoutFix.Tests;

public sealed class AppExclusionPolicyTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("LayoutFix.exe", true)]
    [InlineData("explorer.exe", true)]
    [InlineData("Taskmgr", true)]
    [InlineData("notepad.exe", false)]
    [InlineData("Code.exe", false)]
    public void IsSystemOrSelfProcess_FiltersSystemAndSelfProcesses(string? processName, bool expected)
    {
        Assert.Equal(expected, AppExclusionPolicy.IsSystemOrSelfProcess(processName));
    }

    [Fact]
    public void SetMode_TransitionsCleanlyBetweenAllManualAndDisabled()
    {
        var settings = new AppSettings
        {
            BlacklistedProcesses = [],
            AutoConversionBlacklistedProcesses = []
        };

        Assert.Equal(AppExclusionMode.AllAllowed, AppExclusionPolicy.GetMode(settings, "notepad.exe"));

        Assert.True(AppExclusionPolicy.SetMode(settings, "notepad", AppExclusionMode.ManualOnly));
        Assert.Equal(AppExclusionMode.ManualOnly, AppExclusionPolicy.GetMode(settings, "notepad.exe"));
        Assert.Contains("notepad.exe", settings.AutoConversionBlacklistedProcesses);
        Assert.Empty(settings.BlacklistedProcesses);

        Assert.True(AppExclusionPolicy.SetMode(settings, "NOTEPAD.EXE", AppExclusionMode.Disabled));
        Assert.Equal(AppExclusionMode.Disabled, AppExclusionPolicy.GetMode(settings, "notepad"));
        Assert.Contains("notepad.exe", settings.BlacklistedProcesses, StringComparer.OrdinalIgnoreCase);
        Assert.Empty(settings.AutoConversionBlacklistedProcesses);

        Assert.False(AppExclusionPolicy.SetMode(settings, "notepad.exe", AppExclusionMode.Disabled));

        Assert.True(AppExclusionPolicy.SetMode(settings, "notepad.exe", AppExclusionMode.AllAllowed));
        Assert.Equal(AppExclusionMode.AllAllowed, AppExclusionPolicy.GetMode(settings, "notepad.exe"));
        Assert.Empty(settings.BlacklistedProcesses);
        Assert.Empty(settings.AutoConversionBlacklistedProcesses);
    }
}
