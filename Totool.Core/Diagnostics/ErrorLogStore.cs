using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Totool.Core.Diagnostics;

public sealed record ErrorLogEntry
{
    public long Id { get; init; }
    public DateTimeOffset TimestampUtc { get; init; }
    public required string Source { get; init; }
    public string? ToolId { get; init; }
    public string? FileExtension { get; init; }
    public required string Message { get; init; }
    public string? Details { get; init; }
    public string? AppVersion { get; init; }
}

public static class ErrorLogStore
{
    private const int MaxEntries = 500;
    private static readonly object DbLock = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string DefaultDbPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Totool",
        "diagnostics.db");

    public static void Log(
        string source,
        string message,
        string? toolId = null,
        string? fileExtension = null,
        Exception? exception = null,
        string? dbPath = null)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        try
        {
            var path = dbPath ?? DefaultDbPath;
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            lock (DbLock)
            {
                using var conn = OpenConnection(path);
                EnsureSchema(conn);

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = """
                        INSERT INTO error_logs (timestamp_utc, source, tool_id, file_ext, message, details, app_version)
                        VALUES ($ts, $src, $tool, $ext, $msg, $det, $ver);
                        """;
                    cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("$src", source);
                    cmd.Parameters.AddWithValue("$tool", (object?)toolId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$ext", (object?)fileExtension ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$msg", message.Trim());
                    cmd.Parameters.AddWithValue("$det", (object?)FormatExceptionDetails(exception) ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$ver", GetAppVersion());
                    cmd.ExecuteNonQuery();
                }

                using var prune = conn.CreateCommand();
                prune.CommandText = """
                    DELETE FROM error_logs
                    WHERE id NOT IN (SELECT id FROM error_logs ORDER BY id DESC LIMIT $max);
                    """;
                prune.Parameters.AddWithValue("$max", MaxEntries);
                prune.ExecuteNonQuery();
            }
        }
        catch
        {
            // Diagnostics logging must never crash the application or Explorer.
        }
    }

    public static IReadOnlyList<ErrorLogEntry> GetRecent(int limit = 100, string? dbPath = null)
    {
        try
        {
            var path = dbPath ?? DefaultDbPath;
            if (!File.Exists(path))
            {
                return [];
            }

            lock (DbLock)
            {
                using var conn = OpenConnection(path);
                EnsureSchema(conn);

                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    SELECT id, timestamp_utc, source, tool_id, file_ext, message, details, app_version
                    FROM error_logs
                    ORDER BY id DESC
                    LIMIT $limit;
                    """;
                cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, MaxEntries));

                var list = new List<ErrorLogEntry>();
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var tsRaw = reader.GetString(1);
                    _ = DateTimeOffset.TryParse(tsRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var ts);
                    list.Add(new ErrorLogEntry
                    {
                        Id = reader.GetInt64(0),
                        TimestampUtc = ts,
                        Source = reader.GetString(2),
                        ToolId = reader.IsDBNull(3) ? null : reader.GetString(3),
                        FileExtension = reader.IsDBNull(4) ? null : reader.GetString(4),
                        Message = reader.GetString(5),
                        Details = reader.IsDBNull(6) ? null : reader.GetString(6),
                        AppVersion = reader.IsDBNull(7) ? null : reader.GetString(7),
                    });
                }

                return list;
            }
        }
        catch
        {
            return [];
        }
    }

    public static int GetCount(string? dbPath = null)
    {
        try
        {
            var path = dbPath ?? DefaultDbPath;
            if (!File.Exists(path))
            {
                return 0;
            }

            lock (DbLock)
            {
                using var conn = OpenConnection(path);
                EnsureSchema(conn);

                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM error_logs;";
                return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }
        catch
        {
            return 0;
        }
    }

    public static void Clear(string? dbPath = null)
    {
        try
        {
            var path = dbPath ?? DefaultDbPath;
            if (!File.Exists(path))
            {
                return;
            }

            lock (DbLock)
            {
                using var conn = OpenConnection(path);
                EnsureSchema(conn);
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM error_logs;";
                cmd.ExecuteNonQuery();
            }
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }

    public static string ExportAsText(IReadOnlyList<ErrorLogEntry> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Totool Diagnostics Report");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Exported: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"App Version: {GetAppVersion()}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"OS: {Environment.OSVersion}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Total Entries: {entries.Count}");
        sb.AppendLine(new string('=', 60));

        foreach (var entry in entries)
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{entry.TimestampUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}] {entry.Source} | Tool: {entry.ToolId ?? "-"} | Ext: {entry.FileExtension ?? "-"}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"Message: {entry.Message}");
            if (!string.IsNullOrWhiteSpace(entry.Details))
            {
                sb.AppendLine("Details:");
                sb.AppendLine(entry.Details);
            }
            sb.AppendLine(new string('-', 40));
        }

        return sb.ToString();
    }

    public static string ExportAsJson(IReadOnlyList<ErrorLogEntry> entries) =>
        JsonSerializer.Serialize(new
        {
            ExportedAt = DateTimeOffset.Now,
            AppVersion = GetAppVersion(),
            OsVersion = Environment.OSVersion.ToString(),
            Entries = entries,
        }, JsonOptions);

    private static SqliteConnection OpenConnection(string path)
    {
        var conn = new SqliteConnection($"Data Source={path};Mode=ReadWriteCreate;");
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=3000;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    private static void EnsureSchema(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS error_logs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                timestamp_utc TEXT NOT NULL,
                source TEXT NOT NULL,
                tool_id TEXT,
                file_ext TEXT,
                message TEXT NOT NULL,
                details TEXT,
                app_version TEXT
            );
            """;
        cmd.ExecuteNonQuery();
    }

    private static string? FormatExceptionDetails(Exception? ex) =>
        ex?.ToString();

    private static string GetAppVersion()
    {
        try
        {
            var pkgVer = Windows.ApplicationModel.Package.Current.Id.Version;
            return $"{pkgVer.Major}.{pkgVer.Minor}.{pkgVer.Build}.{pkgVer.Revision}";
        }
        catch
        {
            return Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.1.8.0";
        }
    }
}
