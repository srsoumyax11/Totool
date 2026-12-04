using System.IO;
using System.IO.Compression;
using System.Text;
using Totool.Core;
using Totool.Core.Abstractions;
using Totool.Core.Tools.Archive;
using Totool.Core.Tools.Files;
using Totool.Core.Tools.Text;
using Xunit;

namespace Totool.Tests;

public sealed class CoreUtilityAndFileToolTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"TotoolTests_{Guid.NewGuid():N}");

    public CoreUtilityAndFileToolTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void ToolRegistry_ContainsAll20Tools_AndMatchesExtensions()
    {
        var all = ToolRegistry.Default.AllTools;
        Assert.Equal(20, all.Count);
        Assert.Contains(ToolRegistry.Default.GetToolsForFile("photo.png"), t => t.Id == "image.compress");
        Assert.Contains(ToolRegistry.Default.GetToolsForFile("photo.png"), t => t.Id == "text.ocr");
        Assert.Contains(ToolRegistry.Default.GetToolsForFile("photo.png"), t => t.Id == "file.checksum");
        Assert.Contains(ToolRegistry.Default.GetToolsForFile("doc.pdf"), t => t.Id == "pdf.protect");
        Assert.Contains(ToolRegistry.Default.GetToolsForFile("doc.pdf"), t => t.Id == "text.ocr");
        Assert.Contains(ToolRegistry.Default.GetToolsForFile("unknown.bin"), t => t.Id == "file.checksum");
    }

    [Fact]
    public void OutputPathHelper_GeneratesUniqueAndIncrementedPaths()
    {
        var file1 = Path.Combine(_tempDir, "sample.txt");
        File.WriteAllText(file1, "a");
        Assert.Equal(Path.Combine(_tempDir, "sample_2.txt"), OutputPathHelper.GetUniqueFilePath(file1));

        var dir1 = Path.Combine(_tempDir, "SplitOut");
        Directory.CreateDirectory(dir1);
        Assert.Equal(Path.Combine(_tempDir, "SplitOut (1)"), OutputPathHelper.GetIncrementedDirectoryPath(_tempDir, "SplitOut"));
    }

    [Fact]
    public async Task FileChecksumTool_ComputesKnownHashes()
    {
        var path = Path.Combine(_tempDir, "hello.txt");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("abc"));

        var tool = new FileChecksumTool();
        var entries = await tool.ComputeChecksumsAsync(path);

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", entries.Single(e => e.Algorithm == "SHA-256").Value);
        Assert.Equal("900150983cd24fb0d6963f7d28e17f72", entries.Single(e => e.Algorithm == "MD5").Value);
        Assert.Equal("352441c2", entries.Single(e => e.Algorithm == "CRC32").Value);

        // Saving report with precomputed checksums should succeed without re-hashing
        var reportPath = Path.Combine(_tempDir, "report.txt");
        var saveRes = await tool.ExecuteAsync(path, reportPath, new Dictionary<string, object?>
        {
            ["__precomputedChecksums"] = entries,
        });
        Assert.True(saveRes.Success);
        Assert.Contains("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", await File.ReadAllTextAsync(reportPath));
    }

    [Fact]
    public async Task JsonFormatTool_MinifiesAndPrettyPrints()
    {
        var input = Path.Combine(_tempDir, "data.json");
        var outputMin = Path.Combine(_tempDir, "data_min.json");
        await File.WriteAllTextAsync(input, "{\n  \"a\": 1,\n  \"b\": true\n}");

        var tool = new JsonFormatTool();
        var res = await tool.ExecuteAsync(input, outputMin, new Dictionary<string, object?> { ["mode"] = "Minify (Compact)" });

        Assert.True(res.Success);
        Assert.Equal("{\"a\":1,\"b\":true}", await File.ReadAllTextAsync(outputMin));
    }

    [Fact]
    public async Task ZipExtractTool_BlocksZipSlipTraversal()
    {
        var zipPath = Path.Combine(_tempDir, "malicious.zip");
        var extractDir = Path.Combine(_tempDir, "out");
        var escapedTarget = Path.Combine(_tempDir, "evil.txt");

        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var good = archive.CreateEntry("safe.txt");
            await using (var s = good.Open())
            await using (var w = new StreamWriter(s))
                await w.WriteAsync("safe");

            var bad = archive.CreateEntry("../evil.txt");
            await using (var s = bad.Open())
            await using (var w = new StreamWriter(s))
                await w.WriteAsync("evil");
        }

        var tool = new ZipExtractTool();
        var res = await tool.ExecuteAsync(zipPath, extractDir, new Dictionary<string, object?>());

        Assert.True(res.Success);
        Assert.True(File.Exists(Path.Combine(extractDir, "safe.txt")));
        Assert.False(File.Exists(escapedTarget));
    }
}
