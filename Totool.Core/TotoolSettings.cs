using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Totool.Core.Abstractions;

namespace Totool.Core;

public sealed class TotoolSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private static readonly object CacheLock = new();
    private static TotoolSettings? _cached;
    private static DateTime _cachedWriteUtc;

    public List<string> DisabledToolIds { get; set; } = [];
    public string? SupporterKey { get; set; }
    public Dictionary<string, Dictionary<string, string>> ToolPreferences { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsSupporter => !string.IsNullOrWhiteSpace(SupporterKey);

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Totool",
        "settings.json");

    public bool IsToolEnabled(string toolId) =>
        !DisabledToolIds.Contains(toolId, StringComparer.OrdinalIgnoreCase);

    public void SetToolEnabled(string toolId, bool enabled)
    {
        DisabledToolIds.RemoveAll(id => string.Equals(id, toolId, StringComparison.OrdinalIgnoreCase));
        if (!enabled)
        {
            DisabledToolIds.Add(toolId);
        }
    }

    public string? GetToolPreference(string toolId, string optionId)
    {
        if (ToolPreferences.TryGetValue(toolId, out var map)
            && map.TryGetValue(optionId, out var val))
        {
            return val;
        }
        return null;
    }

    public void SetToolPreferences(
        string toolId,
        IEnumerable<ToolOptionDescriptor> descriptors,
        IReadOnlyDictionary<string, object?> values)
    {
        var descriptorMap = descriptors.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, value) in values)
        {
            if (key.StartsWith("__", StringComparison.Ordinal)
                || !descriptorMap.TryGetValue(key, out var desc))
            {
                continue;
            }

            if (desc.Kind is ToolOptionKind.Password or ToolOptionKind.Info or ToolOptionKind.ActionSequence)
            {
                continue;
            }

            if (string.Equals(toolId, "image.resize", StringComparison.OrdinalIgnoreCase)
                && (string.Equals(key, "maxWidth", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(key, "maxHeight", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var str = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (str is not null)
            {
                saved[key] = str;
            }
        }

        ToolPreferences[toolId] = saved;
    }

    public static TotoolSettings Load()
    {
        try
        {
            var path = SettingsPath;
            if (!File.Exists(path))
            {
                return new TotoolSettings();
            }

            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<TotoolSettings>(json, JsonOptions) ?? new TotoolSettings();
        }
        catch
        {
            return new TotoolSettings();
        }
    }

    public static TotoolSettings LoadCached()
    {
        var path = SettingsPath;
        var writeUtc = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;

        lock (CacheLock)
        {
            if (_cached is not null && _cachedWriteUtc == writeUtc)
            {
                return _cached;
            }

            _cached = Load();
            _cachedWriteUtc = writeUtc;
            return _cached;
        }
    }

    public void Save()
    {
        var path = SettingsPath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(this, JsonOptions);
        var tempPath = Path.Combine(
            dir ?? Path.GetTempPath(),
            $".settings_{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* best-effort cleanup */ }
            }
            throw;
        }

        lock (CacheLock)
        {
            _cached = this;
            _cachedWriteUtc = File.GetLastWriteTimeUtc(path);
        }
    }
}
