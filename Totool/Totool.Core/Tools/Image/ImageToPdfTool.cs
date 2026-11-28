using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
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

            using var img = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
            using var imgBuffer = new MemoryStream();
            if (lossless)
            {
                await img.SaveAsPngAsync(imgBuffer, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await img.SaveAsJpegAsync(imgBuffer, new JpegEncoder { Quality = 85 }, cancellationToken).ConfigureAwait(false);
            }
            var encodedBytes = imgBuffer.ToArray();

            var page = document.AddPage();
            ConfigurePageSize(page, pageSizeChoice, img.Width, img.Height, marginPt);

            using (var gfx = XGraphics.FromPdfPage(page))
            using (var imageStream = new MemoryStream(encodedBytes, 0, encodedBytes.Length, writable: false, publiclyVisible: true))
            using (var xImg = XImage.FromStream(imageStream))
            {
                var availW = Math.Max(1, page.Width.Point - marginPt * 2);
                var availH = Math.Max(1, page.Height.Point - marginPt * 2);

                var scale = Math.Min(availW / img.Width, availH / img.Height);
                var drawW = img.Width * scale;
                var drawH = img.Height * scale;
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

        var pageSizeChoice = ToolOptionHelper.GetString(options, "pageSize", "Fit to Image");
        var marginChoice = ToolOptionHelper.GetString(options, "margin", "None (0 pt)");
        var lossless = ToolOptionHelper.GetString(options, "compression", "Balanced (Smaller PDF)")
            .StartsWith("Lossless", StringComparison.OrdinalIgnoreCase);

        using var img = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        using var ms = new MemoryStream();
        if (lossless)
        {
            await img.SaveAsPngAsync(ms, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await img.SaveAsJpegAsync(ms, new JpegEncoder { Quality = 85 }, cancellationToken).ConfigureAwait(false);
        }

        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(img, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new ToolPreviewResult
        {
            SummaryText = $"{pageSizeChoice} • {marginChoice}  •  Est. {ImageToolHelpers.FormatBytes(ms.Length)} / page",
            PreviewImageBytes = thumbBytes,
        };
    }

    private static double ResolveMargin(string marginChoice) =>
        marginChoice switch
        {
            "Small (20 pt)" => 20.0,
            "Medium (40 pt)" => 40.0,
            _ => 0.0,
        };

    private static void ConfigurePageSize(PdfPage page, string pageSizeChoice, int imgW, int imgH, double marginPt)
    {
        if (pageSizeChoice == "Fit to Image")
        {
            page.Width = XUnit.FromPoint(imgW * 72.0 / 96.0 + marginPt * 2);
            page.Height = XUnit.FromPoint(imgH * 72.0 / 96.0 + marginPt * 2);
        }
        else if (pageSizeChoice == "A4 Landscape")
        {
            page.Size = PageSize.A4;
            page.Orientation = PageOrientation.Landscape;
        }
        else if (pageSizeChoice == "Letter Portrait")
        {
            page.Size = PageSize.Letter;
            page.Orientation = PageOrientation.Portrait;
        }
        else
        {
            page.Size = PageSize.A4;
            page.Orientation = PageOrientation.Portrait;
        }
    }
}
