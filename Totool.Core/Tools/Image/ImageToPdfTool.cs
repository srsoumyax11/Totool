using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Totool.Core.Abstractions;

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
        var marginPt = ResolveMargin(ToolOptionHelper.GetString(options, "margin", "None (0 pt)"));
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

            var page = document.AddPage();
            ConfigurePageSize(page, pageSizeChoice, img.PixelWidth, img.PixelHeight, marginPt);

            using (var gfx = XGraphics.FromPdfPage(page))
            using (var imageStream = new MemoryStream(encodedBytes, 0, encodedBytes.Length, writable: false, publiclyVisible: true))
            using (var xImg = XImage.FromStream(imageStream))
            {
                var availW = Math.Max(1, page.Width.Point - marginPt * 2);
                var availH = Math.Max(1, page.Height.Point - marginPt * 2);

                var scale = Math.Min(availW / img.PixelWidth, availH / img.PixelHeight);
                var drawW = img.PixelWidth * scale;
                var drawH = img.PixelHeight * scale;
                var x = (page.Width.Point - drawW) / 2.0;
                var y = (page.Height.Point - drawH) / 2.0;

                gfx.DrawImage(xImg, x, y, drawW, drawH);
            }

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

    private static double ResolveMargin(string choice) =>
        choice switch
        {
            "Small (20 pt)" => 20.0,
            "Medium (40 pt)" => 40.0,
            _ => 0.0,
        };

    private static void ConfigurePageSize(PdfPage page, string choice, int imgW, int imgH, double marginPt)
    {
        switch (choice)
        {
            case "A4 Portrait":
                page.Size = PageSize.A4;
                page.Orientation = PageOrientation.Portrait;
                break;
            case "A4 Landscape":
                page.Size = PageSize.A4;
                page.Orientation = PageOrientation.Landscape;
                break;
            case "Letter Portrait":
                page.Size = PageSize.Letter;
                page.Orientation = PageOrientation.Portrait;
                break;
            default:
                page.Width = XUnit.FromPoint(imgW * 0.75 + marginPt * 2);
                page.Height = XUnit.FromPoint(imgH * 0.75 + marginPt * 2);
                break;
        }
    }
}
