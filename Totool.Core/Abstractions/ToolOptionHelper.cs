using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Totool.Core.Abstractions;

internal static class ToolOptionHelper
{
    public static int GetInt(IReadOnlyDictionary<string, object?> options, string key, int fallback)
    {
        if (!options.TryGetValue(key, out var raw) || raw is null)
        {
            return fallback;
        }

        return raw switch
        {
            int i => i,
            double d => (int)Math.Round(d),
            long l => (int)l,
            string s when int.TryParse(s, out var parsed) => parsed,
            _ => fallback,
        };
    }

    public static bool GetBool(IReadOnlyDictionary<string, object?> options, string key, bool fallback)
    {
        if (!options.TryGetValue(key, out var raw) || raw is null)
        {
            return fallback;
        }

        return raw switch
        {
            bool b => b,
            string s when bool.TryParse(s, out var parsed) => parsed,
            _ => fallback,
        };
    }

    public static string GetString(IReadOnlyDictionary<string, object?> options, string key, string fallback)
    {
        if (!options.TryGetValue(key, out var raw) || raw is null)
        {
            return fallback;
        }

        var str = raw.ToString();
        return string.IsNullOrWhiteSpace(str) ? fallback : str;
    }

    /// <summary>
    /// Writes via a temporary file in the target directory and atomically replaces <paramref name="outputPath"/>,
    /// so overwriting the original file is safe even if an error occurs mid-write.
    /// </summary>
    public static async Task<long> WriteAtomicAsync(
        string outputPath,
        Func<Stream, Task> writeAction,
        CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = Path.Combine(
            dir ?? Path.GetTempPath(),
            $".totool_{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await writeAction(fs).ConfigureAwait(false);
                await fs.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            var outputBytes = new FileInfo(tempPath).Length;
            File.Move(tempPath, outputPath, overwrite: true);
            return outputBytes;
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* best-effort cleanup */ }
            }
            throw;
        }
    }
}
