using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf.IO;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Pdf;

public sealed class PdfStripMetadataTool : ITool, IBatchTool, IMetadataInspector
{
    public const string ToolId = "pdf.strip";

    public string Id => ToolId;
    public string Category => "PDF";
    public string Name => "Remove Metadata";
    public string Description => "Inspect and clear Author, Title, Subject, Keywords, Creator, Producer, and XMP.";
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<string> SupportedExtensions { get; } = [".pdf"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } = [];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_clean.pdf"));
    }

    public string GetDefaultBatchOutputPath(IReadOnlyList<string> inputPaths, IReadOnlyDictionary<string, object?> options) =>
        Path.GetDirectoryName(inputPaths[0]) ?? string.Empty;

    public Task<ToolExecutionResult> ExecuteBatchAsync(
        IReadOnlyList<string> inputPaths,
        string outputPathOrFolder,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default) =>
        BatchToolHelper.RunPerFileBatchAsync(this, inputPaths, outputPathOrFolder, options, progress, cancellationToken);

    public Task<IReadOnlyList<MetadataItem>> InspectMetadataAsync(
        string inputPath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return Task.FromResult<IReadOnlyList<MetadataItem>>([]);
        }

        using var document = PdfReader.Open(inputPath, PdfDocumentOpenMode.Import);
        var items = new List<MetadataItem>();

        void AddIfPresent(string key, string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                items.Add(new MetadataItem { Key = key, Label = label, ValuePreview = value.Trim() });
            }
        }

        AddIfPresent("pdf.title", "Title", document.Info.Title);
        AddIfPresent("pdf.author", "Author", document.Info.Author);
        AddIfPresent("pdf.subject", "Subject", document.Info.Subject);
        AddIfPresent("pdf.keywords", "Keywords", document.Info.Keywords);
        AddIfPresent("pdf.creator", "Creator App", document.Info.Creator);
        AddIfPresent("pdf.producer", "Producer", document.Info.Producer);

        if (document.Internals.Catalog.Elements.ContainsKey("/Metadata"))
        {
            items.Add(new MetadataItem
            {
                Key = "pdf.xmp",
                Label = "XMP Metadata Stream",
                ValuePreview = "Embedded XML metadata",
            });
        }

        return Task.FromResult<IReadOnlyList<MetadataItem>>(items);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(
        string inputPath,
        string outputPath,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return ToolExecutionResult.Fail($"Input file not found: {inputPath}");
        }

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.15);

        using var document = PdfToolHelpers.OpenDocument(inputPath, PdfDocumentOpenMode.Modify);
        var removeKeysRaw = ToolOptionHelper.GetString(options, "__removeMetadataKeys", string.Empty);

        if (!options.ContainsKey("__removeMetadataKeys"))
        {
            document.Info.Title = string.Empty;
            document.Info.Author = string.Empty;
            document.Info.Subject = string.Empty;
            document.Info.Keywords = string.Empty;
            document.Info.Creator = string.Empty;
            document.Info.Elements.Remove("/Producer");
            document.Internals.Catalog.Elements.Remove("/Metadata");
        }
        else if (!string.IsNullOrWhiteSpace(removeKeysRaw))
        {
            var keys = removeKeysRaw
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (keys.Contains("pdf.title")) document.Info.Title = string.Empty;
            if (keys.Contains("pdf.author")) document.Info.Author = string.Empty;
            if (keys.Contains("pdf.subject")) document.Info.Subject = string.Empty;
            if (keys.Contains("pdf.keywords")) document.Info.Keywords = string.Empty;
            if (keys.Contains("pdf.creator")) document.Info.Creator = string.Empty;
            if (keys.Contains("pdf.producer")) document.Info.Elements.Remove("/Producer");
            if (keys.Contains("pdf.xmp")) document.Internals.Catalog.Elements.Remove("/Metadata");
        }

        progress?.Report(0.65);

        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPath,
            stream =>
            {
                document.Save(stream, closeStream: false);
                return Task.CompletedTask;
            },
            cancellationToken).ConfigureAwait(false);

        progress?.Report(1.0);
        return ToolExecutionResult.Ok(outputPath, originalBytes, outputBytes);
    }
}
