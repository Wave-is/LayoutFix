using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LayoutFix.Core.Models;

namespace LayoutFix.Core.Services;

public enum AppExclusionMode
{
    AllAllowed,
    ManualOnly,
    Disabled
}

public static class AppExclusionPolicy
{
    private static readonly HashSet<string> SystemOrSelfProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "LayoutFix",
        "explorer",
        "ShellExperienceHost",
        "SearchHost",
        "SearchApp",
        "StartMenuExperienceHost",
        "LockApp",
        "Taskmgr",
        "dwm"
    };

    public static string NormalizeProcessName(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return string.Empty;

        var fileName = Path.GetFileName(processName.Trim().Trim('"'));
        return fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? fileName[..^4]
            : fileName;
    }

    public static string FormatCanonicalProcessName(string? processName)
    {
        var normalized = NormalizeProcessName(processName);
        return normalized.Length == 0 ? string.Empty : $"{normalized}.exe";
    }

    public static bool IsSystemOrSelfProcess(string? processName)
    {
        var normalized = NormalizeProcessName(processName);
        return normalized.Length == 0 || SystemOrSelfProcessNames.Contains(normalized);
    }

    public static bool ProcessNamesEqual(string? left, string? right) =>
        string.Equals(
            NormalizeProcessName(left),
            NormalizeProcessName(right),
            StringComparison.OrdinalIgnoreCase);

    public static AppExclusionMode GetMode(AppSettings settings, string? processName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = NormalizeProcessName(processName);
        if (normalized.Length == 0)
            return AppExclusionMode.AllAllowed;

        if (settings.BlacklistedProcesses.Any(entry => ProcessNamesEqual(entry, normalized)))
            return AppExclusionMode.Disabled;

        if (settings.AutoConversionBlacklistedProcesses.Any(entry => ProcessNamesEqual(entry, normalized)))
            return AppExclusionMode.ManualOnly;

        return AppExclusionMode.AllAllowed;
    }

    public static bool SetMode(AppSettings settings, string? processName, AppExclusionMode mode)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var canonical = FormatCanonicalProcessName(processName);
        if (canonical.Length == 0)
            return false;

        if (GetMode(settings, canonical) == mode)
            return false;

        settings.BlacklistedProcesses.RemoveAll(entry => ProcessNamesEqual(entry, canonical));
        settings.AutoConversionBlacklistedProcesses.RemoveAll(entry => ProcessNamesEqual(entry, canonical));

        switch (mode)
        {
            case AppExclusionMode.ManualOnly:
                settings.AutoConversionBlacklistedProcesses.Add(canonical);
                break;
            case AppExclusionMode.Disabled:
                settings.BlacklistedProcesses.Add(canonical);
                break;
        }

        return true;
    }
}
