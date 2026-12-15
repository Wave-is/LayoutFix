using System;
using System.Collections.Generic;

namespace LayoutFix.Core.Models;

public sealed class ProfileSyncPayload
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public List<string> UserExceptions { get; set; } = [];
    public Dictionary<string, string> UserAutocorrect { get; set; } = new();
    public Dictionary<string, string> TranslationGlossary { get; set; } = new();
    public List<HotkeyConfig> HotkeyConfigs { get; set; } = [];
    public List<string> BlacklistedProcesses { get; set; } = [];
    public List<string> AutoConversionBlacklistedProcesses { get; set; } = [];
    public List<string> DisabledLanguages { get; set; } = [];
    public List<string> LayoutOrder { get; set; } = [];
    public bool SmartCapsLockEnabled { get; set; } = true;
    public bool RememberLayoutPerApp { get; set; } = false;
    public string TranslateLang1 { get; set; } = "en";
    public string TranslateLang2 { get; set; } = "ru";
    public string TranslateLang3 { get; set; } = "uk";
    public string TransliterationTable { get; set; } = "GOST";
}
