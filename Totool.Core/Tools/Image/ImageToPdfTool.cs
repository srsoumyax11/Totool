using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf;
using Totool.Core.Abstractions;
using Totool.Core.Tools.Pdf;

namespace Totool.Core.Tools.Image;

public sealed class ImageToPdfTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "image.topdf";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Convert to PDF";
    public string Description => "Create a PDF document from one or more images.";
    public bool CombinesToSingleFile => true;

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "pageSize",
            Label = "Page Size",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "Fit to Image",
            Choices = ["Fit to Image", "A4 Portrait", "A4 Landscape", "Letter Portrait"],
        },
        new()
        {
            Id = "margin",
            Label = "Margin",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "None (0 pt)",
            Choices = ["None (0 pt)", "Small (20 pt)", "Medium (40 pt)"],
        },
        new()
        {
            Id = "compression",
            Label = "PDF Image Quality",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "Balanced (Smaller PDF)",
            Choices = ["Balanced (Smaller PDF)", "Lossless (Original Pixels)"],
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}.pdf"));
    }

    public string GetDefaultBatchOutputPath(IReadOnlyList<string> inputPaths, IReadOnlyDictionary<string, object?> options)
    {
        var first = inputPaths[0];
        var dir = Path.GetDirectoryName(first) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(first);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_combined.pdf"));
    }

    public Task<ToolExecutionResult> ExecuteAsync(
        string inputPath,
        string outputPath,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default) =>
        ExecuteBatchAsync([inputPath], outputPath, options, progress, cancellationToken);

    public async Task<ToolExecutionResult> ExecuteBatchAsync(
        IReadOnlyList<string> inputPaths,
        string outputPathOrFolder,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (inputPaths.Count == 0)
        {
            return ToolExecutionResult.Fail("No input images selected.");
        }

        var pageSizeChoice = ToolOptionHelper.GetString(options, "pageSize", "Fit to Image");
        var marginPt = PdfToolHelpers.ResolveMarginPoints(ToolOptionHelper.GetString(options, "margin", "None (0 pt)"));
        var lossless = ToolOptionHelper.GetString(options, "compression", "Balanced (Smaller PDF)")
            .StartsWith("Lossless", StringComparison.OrdinalIgnoreCase);

        long originalBytes = 0;
        using var document = new PdfDocument();

        for (var i = 0; i < inputPaths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var inputPath = inputPaths[i];
            if (!File.Exists(inputPath))
            {
                return ToolExecutionResult.Fail($"Input file not found: {inputPath}");
            }

            originalBytes += new FileInfo(inputPath).Length;

            using var img = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
            var encodedBytes = await ImageToolHelpers.EncodeAsync(img, lossless ? ".png" : ".jpg", 85, cancellationToken).ConfigureAwait(false);
            PdfToolHelpers.AddImagePage(document, encodedBytes, img.PixelWidth, img.PixelHeight, pageSizeChoice, marginPt);

            progress?.Report(0.8 * ((i + 1) / (double)inputPaths.Count));
        }

        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPathOrFolder,
            stream =>
            {
                document.Save(stream, closeStream: false);
                return Task.CompletedTask;
            },
            cancellationToken).ConfigureAwait(false);

        progress?.Report(1.0);
        return ToolExecutionResult.Ok(outputPathOrFolder, originalBytes, outputBytes);
    }

    public async Task<ToolPreviewResult?> GeneratePreviewAsync(
        string inputPath,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return null;
        }

        var lossless = ToolOptionHelper.GetString(options, "compression", "Balanced (Smaller PDF)")
            .StartsWith("Lossless", StringComparison.OrdinalIgnoreCase);

        using var img = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var encoded = await ImageToolHelpers.EncodeAsync(img, lossless ? ".png" : ".jpg", 85, cancellationToken).ConfigureAwait(false);

        return new ToolPreviewResult
        {
            SummaryText = $"1 page • Est. {ImageToolHelpers.FormatBytes(encoded.Length + 2048)}",
        };
    }

    public async Task<ToolPreviewResult?> GenerateBatchPreviewAsync(
        IReadOnlyList<string> inputPaths,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default)
    {
        if (inputPaths.Count == 0)
        {
            return null;
        }

        var lossless = ToolOptionHelper.GetString(options, "compression", "Balanced (Smaller PDF)")
            .StartsWith("Lossless", StringComparison.OrdinalIgnoreCase);

        long totalEst = 2048;
        foreach (var path in inputPaths)
        {
            if (!File.Exists(path))
            {
                continue;
            }
            using var img = await ImageToolHelpers.LoadSoftwareBitmapAsync(path, cancellationToken).ConfigureAwait(false);
            var encoded = await ImageToolHelpers.EncodeAsync(img, lossless ? ".png" : ".jpg", 85, cancellationToken).ConfigureAwait(false);
            totalEst += encoded.Length;
        }

        return new ToolPreviewResult
        {
            SummaryText = $"{inputPaths.Count} pages • Est. {ImageToolHelpers.FormatBytes(totalEst)}",
        };
    }
}
