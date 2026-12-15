using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using LayoutFix.Core.Interfaces;
using LayoutFix.Core.Models;

namespace LayoutFix.Infrastructure.Services;

public sealed class ProfileSyncService : IProfileSyncService
{
    public const string SyncFileName = "layoutfix-profile.json";

    private static readonly JsonSerializerOptions IndentedSyncOptions = new(AppSettingsContext.Default.Options)
    {
        WriteIndented = true
    };

    private static readonly AppSettingsContext PrettySyncContext = new(IndentedSyncOptions);

    private readonly object _syncGate = new();

    public void ExportToFile(string filePath, AppSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(settings);

        lock (_syncGate)
        {
            var payload = CreatePayload(settings);
            WritePayloadAtomically(filePath, payload);
        }
    }

    public bool ImportFromFile(string filePath, AppSettings target, bool mergeCollections = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(target);

        lock (_syncGate)
        {
            var payload = ReadPayload(filePath);
            return ApplyPayload(payload, target, mergeCollections, applyScalarPreferences: true);
        }
    }

    public ProfileSyncResult TrySyncWithFolder(AppSettings settings, bool forceMerge = false)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (string.IsNullOrWhiteSpace(settings.ProfileSyncDirectory))
            return new ProfileSyncResult(false, false, "not-configured");

        string folder;
        try
        {
            folder = settings.ProfileSyncDirectory.Trim().Trim('"');
            if (!Path.IsPathRooted(folder))
                return new ProfileSyncResult(false, false, "invalid-directory");
            folder = Path.GetFullPath(folder);
        }
        catch (Exception)
        {
            return new ProfileSyncResult(false, false, "invalid-directory");
        }

        if (!Directory.Exists(folder))
            return new ProfileSyncResult(false, false, "directory-missing");

        var syncFilePath = Path.Combine(folder, SyncFileName);
        lock (_syncGate)
        {
            try
            {
                if (!File.Exists(syncFilePath))
                {
                    var initialPayload = CreatePayload(settings);
                    WritePayloadAtomically(syncFilePath, initialPayload);
                    return new ProfileSyncResult(true, false, "exported");
                }

                var remotePayload = ReadPayload(syncFilePath);
                var applyScalars = forceMerge || remotePayload.UpdatedAtUtc > DateTimeOffset.MinValue;
                var localChanged = ApplyPayload(
                    remotePayload,
                    settings,
                    mergeCollections: true,
                    applyScalarPreferences: applyScalars);

                var mergedPayload = CreatePayload(settings);
                if (!PayloadsEqual(remotePayload, mergedPayload))
                    WritePayloadAtomically(syncFilePath, mergedPayload);

                return new ProfileSyncResult(true, localChanged, "synced");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidDataException)
            {
                return new ProfileSyncResult(false, false, "io-or-format-error");
            }
        }
    }

    private static ProfileSyncPayload CreatePayload(AppSettings settings) => new()
    {
        SchemaVersion = 1,
        UpdatedAtUtc = DateTimeOffset.UtcNow,
        UserExceptions = DistinctCaseInsensitive(settings.UserExceptions),
        UserAutocorrect = new Dictionary<string, string>(
            settings.UserAutocorrect ?? new Dictionary<string, string>(),
            StringComparer.OrdinalIgnoreCase),
        TranslationGlossary = new Dictionary<string, string>(
            settings.TranslationGlossary ?? new Dictionary<string, string>(),
            StringComparer.OrdinalIgnoreCase),
        HotkeyConfigs = (settings.HotkeyConfigs ?? [])
            .Select(config => new HotkeyConfig
            {
                Action = config.Action,
                Hotkey = config.Hotkey,
                Preset = config.Preset,
                Enabled = config.Enabled
            })
            .ToList(),
        BlacklistedProcesses = DistinctCaseInsensitive(settings.BlacklistedProcesses),
        AutoConversionBlacklistedProcesses = DistinctCaseInsensitive(settings.AutoConversionBlacklistedProcesses),
        DisabledLanguages = DistinctCaseInsensitive(settings.DisabledLanguages),
        LayoutOrder = DistinctCaseInsensitive(settings.LayoutOrder),
        SmartCapsLockEnabled = settings.SmartCapsLockEnabled,
        RememberLayoutPerApp = settings.RememberLayoutPerApp,
        TranslateLang1 = string.IsNullOrWhiteSpace(settings.TranslateLang1) ? "en" : settings.TranslateLang1,
        TranslateLang2 = string.IsNullOrWhiteSpace(settings.TranslateLang2) ? "ru" : settings.TranslateLang2,
        TranslateLang3 = string.IsNullOrWhiteSpace(settings.TranslateLang3) ? "uk" : settings.TranslateLang3,
        TransliterationTable = string.IsNullOrWhiteSpace(settings.TransliterationTable) ? "GOST" : settings.TransliterationTable
    };

    private static ProfileSyncPayload ReadPayload(string filePath)
    {
        var json = File.ReadAllText(filePath);
        var payload = JsonSerializer.Deserialize(json, PrettySyncContext.ProfileSyncPayload);
        if (payload == null || payload.SchemaVersion < 1)
            throw new InvalidDataException("Profile sync file is invalid or unsupported.");

        payload.UserExceptions ??= [];
        payload.UserAutocorrect ??= new();
        payload.TranslationGlossary ??= new();
        payload.HotkeyConfigs ??= [];
        payload.BlacklistedProcesses ??= [];
        payload.AutoConversionBlacklistedProcesses ??= [];
        payload.DisabledLanguages ??= [];
        payload.LayoutOrder ??= [];
        return payload;
    }

    private static void WritePayloadAtomically(string filePath, ProfileSyncPayload payload)
    {
        var fullPath = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);
        var tempPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            var json = JsonSerializer.Serialize(payload, PrettySyncContext.ProfileSyncPayload);
            File.WriteAllText(tempPath, json);
            if (File.Exists(fullPath))
                File.Replace(tempPath, fullPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            else
                File.Move(tempPath, fullPath);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }

    private static bool ApplyPayload(
        ProfileSyncPayload payload,
        AppSettings target,
        bool mergeCollections,
        bool applyScalarPreferences)
    {
        var changed = false;

        changed |= MergeStringList(
            target.UserExceptions,
            payload.UserExceptions,
            mergeCollections);

        changed |= MergeDictionary(
            target.UserAutocorrect,
            payload.UserAutocorrect,
            mergeCollections);

        changed |= MergeDictionary(
            target.TranslationGlossary,
            payload.TranslationGlossary,
            mergeCollections);

        if (payload.HotkeyConfigs.Count > 0 && !mergeCollections)
        {
            if (!HotkeyListsEqual(target.HotkeyConfigs, payload.HotkeyConfigs))
            {
                target.HotkeyConfigs = payload.HotkeyConfigs
                    .Select(c => new HotkeyConfig
                    {
                        Action = c.Action,
                        Hotkey = c.Hotkey,
                        Preset = c.Preset,
                        Enabled = c.Enabled
                    })
                    .ToList();
                changed = true;
            }
        }
        else if (mergeCollections && payload.HotkeyConfigs.Count > 0 && target.HotkeyConfigs.Count == 0)
        {
            target.HotkeyConfigs = payload.HotkeyConfigs
                .Select(c => new HotkeyConfig
                {
                    Action = c.Action,
                    Hotkey = c.Hotkey,
                    Preset = c.Preset,
                    Enabled = c.Enabled
                })
                .ToList();
            changed = true;
        }

        changed |= MergeStringList(
            target.BlacklistedProcesses,
            payload.BlacklistedProcesses,
            mergeCollections);

        changed |= MergeStringList(
            target.AutoConversionBlacklistedProcesses,
            payload.AutoConversionBlacklistedProcesses,
            mergeCollections);

        changed |= MergeStringList(
            target.DisabledLanguages,
            payload.DisabledLanguages,
            mergeCollections);

        if (payload.LayoutOrder.Count > 0 &&
            (!mergeCollections || target.LayoutOrder.Count == 0))
        {
            var imported = DistinctCaseInsensitive(payload.LayoutOrder);
            if (!target.LayoutOrder.SequenceEqual(imported, StringComparer.OrdinalIgnoreCase))
            {
                target.LayoutOrder = imported;
                changed = true;
            }
        }

        if (applyScalarPreferences)
        {
            if (target.SmartCapsLockEnabled != payload.SmartCapsLockEnabled)
            {
                target.SmartCapsLockEnabled = payload.SmartCapsLockEnabled;
                changed = true;
            }

            if (target.RememberLayoutPerApp != payload.RememberLayoutPerApp)
            {
                target.RememberLayoutPerApp = payload.RememberLayoutPerApp;
                changed = true;
            }

            if (!string.IsNullOrWhiteSpace(payload.TranslateLang1) &&
                !string.Equals(target.TranslateLang1, payload.TranslateLang1, StringComparison.OrdinalIgnoreCase))
            {
                target.TranslateLang1 = payload.TranslateLang1;
                changed = true;
            }

            if (!string.IsNullOrWhiteSpace(payload.TranslateLang2) &&
                !string.Equals(target.TranslateLang2, payload.TranslateLang2, StringComparison.OrdinalIgnoreCase))
            {
                target.TranslateLang2 = payload.TranslateLang2;
                changed = true;
            }

            if (!string.IsNullOrWhiteSpace(payload.TranslateLang3) &&
                !string.Equals(target.TranslateLang3, payload.TranslateLang3, StringComparison.OrdinalIgnoreCase))
            {
                target.TranslateLang3 = payload.TranslateLang3;
                changed = true;
            }

            if (!string.IsNullOrWhiteSpace(payload.TransliterationTable) &&
                !string.Equals(target.TransliterationTable, payload.TransliterationTable, StringComparison.OrdinalIgnoreCase))
            {
                target.TransliterationTable = payload.TransliterationTable;
                changed = true;
            }
        }

        return changed;
    }

    private static bool MergeStringList(
        List<string> target,
        IReadOnlyCollection<string> incoming,
        bool merge)
    {
        var cleaned = DistinctCaseInsensitive(incoming);
        if (!merge)
        {
            if (target.SequenceEqual(cleaned, StringComparer.OrdinalIgnoreCase))
                return false;
            target.Clear();
            target.AddRange(cleaned);
            return true;
        }

        var changed = false;
        foreach (var item in cleaned)
        {
            if (!target.Contains(item, StringComparer.OrdinalIgnoreCase))
            {
                target.Add(item);
                changed = true;
            }
        }
        return changed;
    }

    private static bool MergeDictionary(
        Dictionary<string, string> target,
        IReadOnlyDictionary<string, string> incoming,
        bool merge)
    {
        var changed = false;
        if (!merge)
        {
            if (DictionariesEqual(target, incoming))
                return false;
            target.Clear();
            foreach (var pair in incoming)
            {
                if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrEmpty(pair.Value))
                    target[pair.Key.Trim()] = pair.Value;
            }
            return true;
        }

        foreach (var pair in incoming)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrEmpty(pair.Value))
                continue;

            var existingKey = target.Keys.FirstOrDefault(k =>
                string.Equals(k, pair.Key, StringComparison.OrdinalIgnoreCase));
            if (existingKey == null)
            {
                target[pair.Key.Trim()] = pair.Value;
                changed = true;
            }
        }

        return changed;
    }

    private static List<string> DistinctCaseInsensitive(IEnumerable<string>? source)
    {
        var result = new List<string>();
        if (source == null)
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in source)
        {
            var trimmed = item?.Trim();
            if (!string.IsNullOrEmpty(trimmed) && seen.Add(trimmed))
                result.Add(trimmed);
        }
        return result;
    }

    private static bool PayloadsEqual(ProfileSyncPayload left, ProfileSyncPayload right) =>
        left.SmartCapsLockEnabled == right.SmartCapsLockEnabled &&
        left.RememberLayoutPerApp == right.RememberLayoutPerApp &&
        string.Equals(left.TranslateLang1, right.TranslateLang1, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(left.TranslateLang2, right.TranslateLang2, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(left.TranslateLang3, right.TranslateLang3, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(left.TransliterationTable, right.TransliterationTable, StringComparison.OrdinalIgnoreCase) &&
        SetEquals(left.UserExceptions, right.UserExceptions) &&
        SetEquals(left.BlacklistedProcesses, right.BlacklistedProcesses) &&
        SetEquals(left.AutoConversionBlacklistedProcesses, right.AutoConversionBlacklistedProcesses) &&
        SetEquals(left.DisabledLanguages, right.DisabledLanguages) &&
        left.LayoutOrder.SequenceEqual(right.LayoutOrder, StringComparer.OrdinalIgnoreCase) &&
        DictionariesEqual(left.UserAutocorrect, right.UserAutocorrect) &&
        DictionariesEqual(left.TranslationGlossary, right.TranslationGlossary) &&
        HotkeyListsEqual(left.HotkeyConfigs, right.HotkeyConfigs);

    private static bool SetEquals(IEnumerable<string> left, IEnumerable<string> right) =>
        new HashSet<string>(left, StringComparer.OrdinalIgnoreCase)
            .SetEquals(right);

    private static bool DictionariesEqual(
        IReadOnlyDictionary<string, string> left,
        IReadOnlyDictionary<string, string> right)
    {
        if (left.Count != right.Count)
            return false;

        foreach (var pair in left)
        {
            var match = right.FirstOrDefault(candidate =>
                string.Equals(candidate.Key, pair.Key, StringComparison.OrdinalIgnoreCase));
            if (match.Key == null || !string.Equals(match.Value, pair.Value, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    private static bool HotkeyListsEqual(
        IReadOnlyList<HotkeyConfig> left,
        IReadOnlyList<HotkeyConfig> right)
    {
        if (left.Count != right.Count)
            return false;

        for (var i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i].Action, right[i].Action, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(left[i].Hotkey, right[i].Hotkey, StringComparison.OrdinalIgnoreCase) ||
                left[i].Preset != right[i].Preset ||
                left[i].Enabled != right[i].Enabled)
            {
                return false;
            }
        }
        return true;
    }
}
