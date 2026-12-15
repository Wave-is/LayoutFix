using System;
using System.IO;
using LayoutFix.Core.Models;
using LayoutFix.Infrastructure.Services;

namespace LayoutFix.Tests;

public sealed class ProfileSyncServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(),
        $"LayoutFix.ProfileSyncTests.{Guid.NewGuid():N}");

    [Fact]
    public void ExportAndImport_RoundTripsPortableSettingsWithoutPrivatePathsOrSecrets()
    {
        Directory.CreateDirectory(_tempDirectory);
        var exportPath = Path.Combine(_tempDirectory, "export.json");
        var service = new ProfileSyncService();

        var source = new AppSettings
        {
            UserExceptions = ["layoutfix", "github"],
            UserAutocorrect = new Dictionary<string, string> { ["teh"] = "the" },
            TranslationGlossary = new Dictionary<string, string> { ["API"] = "АПИ" },
            BlacklistedProcesses = ["custom-blocked.exe"],
            AutoConversionBlacklistedProcesses = ["Code.exe"],
            DisabledLanguages = ["uk-UA"],
            LayoutOrder = ["en-US", "ru-RU"],
            SmartCapsLockEnabled = false,
            RememberLayoutPerApp = true,
            TranslateLang1 = "de",
            DiagnosticLogDirectory = @"C:\Secret\LogPath",
            ProfileSyncDirectory = @"C:\Secret\SyncPath",
            AutoStart = true
        };

        service.ExportToFile(exportPath, source);
        var exportedJson = File.ReadAllText(exportPath);
        Assert.DoesNotContain(@"C:\Secret\LogPath", exportedJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"C:\Secret\SyncPath", exportedJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DiagnosticLogDirectory", exportedJson, StringComparison.Ordinal);
        Assert.DoesNotContain("AutoStart", exportedJson, StringComparison.Ordinal);

        var destination = new AppSettings
        {
            UserExceptions = ["localonly"],
            UserAutocorrect = new Dictionary<string, string> { ["omw"] = "on my way" }
        };

        var changed = service.ImportFromFile(exportPath, destination, mergeCollections: true);
        Assert.True(changed);
        Assert.Contains("layoutfix", destination.UserExceptions);
        Assert.Contains("localonly", destination.UserExceptions);
        Assert.Equal("the", destination.UserAutocorrect["teh"]);
        Assert.Equal("on my way", destination.UserAutocorrect["omw"]);
        Assert.Equal("АПИ", destination.TranslationGlossary["API"]);
        Assert.Contains("custom-blocked.exe", destination.BlacklistedProcesses);
        Assert.False(destination.SmartCapsLockEnabled);
        Assert.True(destination.RememberLayoutPerApp);
        Assert.Equal("de", destination.TranslateLang1);
        Assert.Equal(string.Empty, destination.DiagnosticLogDirectory);
        Assert.False(destination.AutoStart);
    }

    [Fact]
    public void TrySyncWithFolder_UnionsRulesAcrossMachines()
    {
        Directory.CreateDirectory(_tempDirectory);
        var service = new ProfileSyncService();

        var pcA = new AppSettings
        {
            ProfileSyncDirectory = _tempDirectory,
            UserExceptions = ["wordA"],
            UserAutocorrect = new Dictionary<string, string> { ["a1"] = "alpha" }
        };
        var initial = service.TrySyncWithFolder(pcA);
        Assert.True(initial.Succeeded);
        Assert.Equal("exported", initial.StatusCode);

        var pcB = new AppSettings
        {
            ProfileSyncDirectory = _tempDirectory,
            UserExceptions = ["wordB"],
            UserAutocorrect = new Dictionary<string, string> { ["b2"] = "beta" }
        };
        var second = service.TrySyncWithFolder(pcB);
        Assert.True(second.Succeeded);
        Assert.True(second.SettingsChanged);
        Assert.Equal("synced", second.StatusCode);
        Assert.Contains("wordA", pcB.UserExceptions);
        Assert.Contains("wordB", pcB.UserExceptions);
        Assert.Equal("alpha", pcB.UserAutocorrect["a1"]);
        Assert.Equal("beta", pcB.UserAutocorrect["b2"]);

        var third = service.TrySyncWithFolder(pcA);
        Assert.True(third.Succeeded);
        Assert.True(third.SettingsChanged);
        Assert.Contains("wordB", pcA.UserExceptions);
        Assert.Equal("beta", pcA.UserAutocorrect["b2"]);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
            Directory.Delete(_tempDirectory, recursive: true);
    }
}
