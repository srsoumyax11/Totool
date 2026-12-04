using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Files;

public sealed class FileChecksumTool : IChecksumInspector
{
    public const string ToolId = "file.checksum";

    private static readonly uint[] Crc32Table = CreateCrc32Table();

    public string Id => ToolId;
    public string Category => "File";
    public string Name => "Checksum / Hash";
    public string Description => "Compute SHA-256, SHA-512, SHA-1, MD5, and CRC32 hashes, verify integrity, or save a report.";
    public bool SupportsOverwrite => false;

    public IReadOnlyList<string> SupportedExtensions { get; } = ["*"];
    public IReadOnlyList<ToolOptionDescriptor> Options { get; } = [];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var name = Path.GetFileName(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{name}_checksums.txt"));
    }

    public async Task<IReadOnlyList<ChecksumEntry>> ComputeChecksumsAsync(
        string inputPath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!System.IO.File.Exists(inputPath))
        {
            return [];
        }

        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var sha512 = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        uint crc = 0xFFFFFFFFu;

        var buffer = new byte[1024 * 1024];
        await using var stream = new FileStream(
            inputPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1024 * 1024,
            useAsync: true);

        var totalBytes = stream.Length;
        long readTotal = 0;

        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            var span = buffer.AsSpan(0, read);
            sha256.AppendData(span);
            sha512.AppendData(span);
            sha1.AppendData(span);
            md5.AppendData(span);
            crc = UpdateCrc32(crc, span);

            readTotal += read;
            if (totalBytes > 0)
            {
                progress?.Report(readTotal / (double)totalBytes);
            }
        }

        crc ^= 0xFFFFFFFFu;
        progress?.Report(1.0);

        return
        [
            new ChecksumEntry { Algorithm = "SHA-256", Value = Convert.ToHexStringLower(sha256.GetHashAndReset()) },
            new ChecksumEntry { Algorithm = "SHA-512", Value = Convert.ToHexStringLower(sha512.GetHashAndReset()) },
            new ChecksumEntry { Algorithm = "SHA-1", Value = Convert.ToHexStringLower(sha1.GetHashAndReset()) },
            new ChecksumEntry { Algorithm = "MD5", Value = Convert.ToHexStringLower(md5.GetHashAndReset()) },
            new ChecksumEntry { Algorithm = "CRC32", Value = crc.ToString("x8", CultureInfo.InvariantCulture) },
        ];
    }

    public async Task<ToolExecutionResult> ExecuteAsync(
        string inputPath,
        string outputPath,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!System.IO.File.Exists(inputPath))
        {
            return ToolExecutionResult.Fail($"Input file not found: {inputPath}");
        }

        var fileInfo = new FileInfo(inputPath);
        var entries = options.TryGetValue("__precomputedChecksums", out var cachedRaw)
            && cachedRaw is IReadOnlyList<ChecksumEntry> cachedEntries
            && cachedEntries.Count > 0
            ? cachedEntries
            : await ComputeChecksumsAsync(inputPath, progress, cancellationToken).ConfigureAwait(false);

        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"File: {fileInfo.Name}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Size: {fileInfo.Length:N0} bytes");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Generated: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine();
        foreach (var entry in entries)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{entry.Algorithm,-8}: {entry.Value}");
        }

        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPath,
            async stream => await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

        return ToolExecutionResult.Ok(outputPath, fileInfo.Length, outputBytes);
    }

    private static uint[] CreateCrc32Table()
    {
        const uint poly = 0xEDB88320u;
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? poly ^ (c >> 1) : c >> 1;
            }
            table[i] = c;
        }
        return table;
    }

    private static uint UpdateCrc32(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var b in data)
        {
            crc = Crc32Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return crc;
    }
}
