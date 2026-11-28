using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Archive;

public sealed class ZipExtractTool : ITool
{
    public const string ToolId = "archive.unzip";

    public string Id => ToolId;
    public string Category => "Archive";
    public string Name => "Extract ZIP";
    public string Description => "Extract all files from a ZIP archive into a folder.";

    public IReadOnlyList<string> SupportedExtensions { get; } = [".zip"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "overwrite",
            Label = "Overwrite existing files",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = true,
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueDirectoryPath(Path.Combine(dir, stem));
    }

    public Task<ToolExecutionResult> ExecuteAsync(
        string inputPath,
        string outputPath,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return Task.FromResult(ToolExecutionResult.Fail($"Input file not found: {inputPath}"));
        }

        var overwrite = ToolOptionHelper.GetBool(options, "overwrite", true);
        var originalBytes = new FileInfo(inputPath).Length;

        var destRoot = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(destRoot);

        long totalExtracted = 0;
        using var archive = ZipFile.OpenRead(inputPath);
        var totalEntries = Math.Max(1, archive.Entries.Count);

        for (var i = 0; i < archive.Entries.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = archive.Entries[i];
            var targetPath = Path.GetFullPath(Path.Combine(destRoot, entry.FullName));

            // Guard against Zip-Slip path traversal
            if (!targetPath.StartsWith(destRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(targetPath, destRoot, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(targetPath);
            }
            else
            {
                var parent = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                entry.ExtractToFile(targetPath, overwrite);
                totalExtracted += entry.Length;
            }

            progress?.Report((i + 1) / (double)totalEntries);
        }

        return Task.FromResult(ToolExecutionResult.Ok(destRoot, originalBytes, totalExtracted));
    }
}
