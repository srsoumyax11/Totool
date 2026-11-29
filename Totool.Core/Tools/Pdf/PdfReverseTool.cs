using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Pdf;

public sealed class PdfReverseTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "pdf.reverse";

    public string Id => ToolId;
    public string Category => "PDF";
    public string Name => "Reverse Pages";
    public string Description => "Reverse the page order of a PDF document.";
    public bool CombinesToSingleFile => false;
    public bool HasVisualPreview => false;

    public IReadOnlyList<string> SupportedExtensions { get; } = [".pdf"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "info",
            Label = "Reverses the page order (last page becomes page 1).",
            Kind = ToolOptionKind.Info,
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_reversed.pdf"));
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

        using var input = PdfToolHelpers.OpenDocument(inputPath, PdfDocumentOpenMode.Import);
        using var output = new PdfDocument();
        for (var i = input.PageCount - 1; i >= 0; i--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.AddPage(input.Pages[i]);
        }

        progress?.Report(0.7);
        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPath,
            stream =>
            {
                output.Save(stream, closeStream: false);
                return Task.CompletedTask;
            },
            cancellationToken).ConfigureAwait(false);

        progress?.Report(1.0);
        return ToolExecutionResult.Ok(outputPath, originalBytes, outputBytes);
    }

    public Task<ToolPreviewResult?> GeneratePreviewAsync(
        string inputPath,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return Task.FromResult<ToolPreviewResult?>(null);
        }

        using var input = PdfToolHelpers.OpenDocument(inputPath, PdfDocumentOpenMode.Import);
        return Task.FromResult<ToolPreviewResult?>(new ToolPreviewResult
        {
            SummaryText = $"{input.PageCount} page(s)  •  Order: {input.PageCount} → 1",
        });
    }
}
