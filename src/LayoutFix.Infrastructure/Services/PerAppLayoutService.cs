using System;
using System.Collections.Generic;
using System.Linq;
using LayoutFix.Core.Services;

namespace LayoutFix.Infrastructure.Services;

public sealed class PerAppLayoutService
{
    private const int MaximumRememberedApps = 128;
    private readonly object _sync = new();
    private readonly Dictionary<string, string> _rememberedLayouts = new(StringComparer.OrdinalIgnoreCase);
    private string _activeProcess = string.Empty;

    public string? GetRememberedLayout(string? processName)
    {
        var normalized = AppExclusionPolicy.NormalizeProcessName(processName);
        if (normalized.Length == 0)
            return null;

        lock (_sync)
        {
            return _rememberedLayouts.TryGetValue(normalized, out var layout)
                ? layout
                : null;
        }
    }

    public bool OnPoll(
        string? processName,
        string? activeLayoutCode,
        bool rememberLayoutEnabled,
        Func<string, bool>? trySwitchLayout)
    {
        if (AppExclusionPolicy.IsSystemOrSelfProcess(processName) ||
            string.IsNullOrWhiteSpace(activeLayoutCode))
        {
            return false;
        }

        var normalized = AppExclusionPolicy.NormalizeProcessName(processName);
        string? layoutToRestore = null;
        lock (_sync)
        {
            if (string.Equals(_activeProcess, normalized, StringComparison.OrdinalIgnoreCase))
            {
                SetRememberedLayoutLocked(normalized, activeLayoutCode);
                return false;
            }

            _activeProcess = normalized;
            if (rememberLayoutEnabled &&
                _rememberedLayouts.TryGetValue(normalized, out var remembered) &&
                !string.Equals(remembered, activeLayoutCode, StringComparison.OrdinalIgnoreCase))
            {
                layoutToRestore = remembered;
            }
            else
            {
                SetRememberedLayoutLocked(normalized, activeLayoutCode);
            }
        }

        if (layoutToRestore != null && trySwitchLayout != null)
        {
            var switched = trySwitchLayout(layoutToRestore);
            if (!switched)
            {
                lock (_sync)
                {
                    if (string.Equals(_activeProcess, normalized, StringComparison.OrdinalIgnoreCase))
                        SetRememberedLayoutLocked(normalized, activeLayoutCode);
                }
            }
            return switched;
        }

        return false;
    }

    private void SetRememberedLayoutLocked(string normalizedProcess, string layoutCode)
    {
        if (_rememberedLayouts.Count >= MaximumRememberedApps &&
            !_rememberedLayouts.ContainsKey(normalizedProcess))
        {
            var oldestKey = _rememberedLayouts.Keys.FirstOrDefault();
            if (oldestKey != null)
                _rememberedLayouts.Remove(oldestKey);
        }

        _rememberedLayouts[normalizedProcess] = layoutCode;
    }
}
