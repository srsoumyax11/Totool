using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf.IO;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Pdf;

public sealed class PdfRotateTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "pdf.rotate";

    private const string RotateLeft = "↺ Rotate Left";
    private const string RotateRight = "↻ Rotate Right";

    public string Id => ToolId;
    public string Category => "PDF";
    public string Name => "Rotate Pages";
    public string Description => "Rotate all pages in the PDF left or right.";
    public bool CombinesToSingleFile => false;
    public bool HasVisualPreview => false;

    public IReadOnlyList<string> SupportedExtensions { get; } = [".pdf"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "actions",
            Label = "Click to Rotate All Pages",
            Kind = ToolOptionKind.ActionSequence,
            DefaultValue = string.Empty,
            Choices = [RotateLeft, RotateRight],
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_rotated.pdf"));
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

        var delta = ResolveNetRotation(options);
        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.15);

        using var document = PdfToolHelpers.OpenDocument(inputPath, PdfDocumentOpenMode.Modify);
        if (delta != 0)
        {
            foreach (var page in document.Pages)
            {
                cancellationToken.ThrowIfCancellationRequested();
                page.Rotate = (page.Rotate + delta) % 360;
            }
        }

        progress?.Report(0.7);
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

    public Task<ToolPreviewResult?> GeneratePreviewAsync(
        string inputPath,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return Task.FromResult<ToolPreviewResult?>(null);
        }

        var delta = ResolveNetRotation(options);
        using var document = PdfReader.Open(inputPath, PdfDocumentOpenMode.Import);
        var label = delta switch
        {
            90 => "Rotated 90° Right",
            180 => "Rotated 180°",
            270 => "Rotated 90° Left",
            _ => "Original orientation",
        };

        return Task.FromResult<ToolPreviewResult?>(new ToolPreviewResult
        {
            SummaryText = $"{label}  •  {document.PageCount} page(s)",
        });
    }

    private static int ResolveNetRotation(IReadOnlyDictionary<string, object?> options)
    {
        var raw = ToolOptionHelper.GetString(options, "actions", string.Empty);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 0;
        }

        var delta = 0;
        foreach (var action in raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (action == RotateRight)
            {
                delta = (delta + 90) % 360;
            }
            else if (action == RotateLeft)
            {
                delta = (delta + 270) % 360;
            }
        }
        return delta;
    }
}
