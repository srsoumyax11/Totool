using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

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
        File.WriteAllText(path, json);

        lock (CacheLock)
        {
            _cached = this;
            _cachedWriteUtc = File.GetLastWriteTimeUtc(path);
        }
    }
}
