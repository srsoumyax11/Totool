using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Totool.Core.Abstractions;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage;
using WinPdfDocument = Windows.Data.Pdf.PdfDocument;
using SharpPdfDocument = PdfSharp.Pdf.PdfDocument;

namespace Totool.Core.Tools.Pdf;

public sealed class PdfSplitAllTool : ITool, IToolPreview
{
    public const string ToolId = "pdf.splitall";

    public string Id => ToolId;
    public string Category => "PDF";
    public string Name => "Split All Pages";
    public string Description => "Split every page into individual PDF files or PNG/JPEG images inside a new folder.";
    public bool HasVisualPreview => false;
    public bool OutputsToFolder => true;
    public bool SupportsOverwrite => false;

    public IReadOnlyList<string> SupportedExtensions { get; } = [".pdf"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "format",
            Label = "Output Format",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "PDF (1 file per page)",
            Choices = ["PDF (1 file per page)", "PNG Images", "JPEG Images"],
        },
        new()
        {
            Id = "dpi",
            Label = "Image Resolution",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "High (200 DPI)",
            Choices = ["Standard (150 DPI)", "High (200 DPI)", "Print (300 DPI)"],
            VisibleWhen = opts => ToolOptionHelper.GetString(opts, "format", "PDF (1 file per page)") != "PDF (1 file per page)",
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetIncrementedDirectoryPath(dir, stem);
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
        var format = ToolOptionHelper.GetString(options, "format", "PDF (1 file per page)");
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        Directory.CreateDirectory(outputPath);

        if (format == "PDF (1 file per page)")
        {
            return await SplitToPdfAsync(inputPath, outputPath, stem, originalBytes, progress, cancellationToken)
                .ConfigureAwait(false);
        }

        var isJpeg = format == "JPEG Images";
        var dpi = ParseDpi(ToolOptionHelper.GetString(options, "dpi", "High (200 DPI)"));
        return await SplitToImagesAsync(inputPath, outputPath, stem, isJpeg, dpi, originalBytes, progress, cancellationToken)
            .ConfigureAwait(false);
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

        try
        {
            using var input = PdfToolHelpers.OpenDocument(inputPath, PdfDocumentOpenMode.Import);
            var format = ToolOptionHelper.GetString(options, "format", "PDF (1 file per page)");
            var summary = format == "PDF (1 file per page)"
                ? $"Splitting into {input.PageCount} PDF file(s)"
                : $"Exporting {input.PageCount} page(s) as {(format == "JPEG Images" ? "JPEG" : "PNG")}";
            return Task.FromResult<ToolPreviewResult?>(new ToolPreviewResult { SummaryText = summary });
        }
        catch
        {
            return Task.FromResult<ToolPreviewResult?>(null);
        }
    }

    private static Task<ToolExecutionResult> SplitToPdfAsync(
        string inputPath,
        string outputFolder,
        string stem,
        long originalBytes,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        using var input = PdfToolHelpers.OpenDocument(inputPath, PdfDocumentOpenMode.Import);
        var pageCount = input.PageCount;
        var width = Math.Max(3, pageCount.ToString(CultureInfo.InvariantCulture).Length);
        long totalOut = 0;

        for (var i = 0; i < pageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pageFile = Path.Combine(outputFolder, $"{stem}_page_{(i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(width, '0')}.pdf");
            using var single = new SharpPdfDocument();
            single.AddPage(input.Pages[i]);
            single.Save(pageFile);
            totalOut += new FileInfo(pageFile).Length;
            progress?.Report((i + 1) / (double)pageCount);
        }

        return Task.FromResult(ToolExecutionResult.Ok(
            outputFolder,
            originalBytes,
            totalOut));
    }

    private static async Task<ToolExecutionResult> SplitToImagesAsync(
        string inputPath,
        string outputFolder,
        string stem,
        bool isJpeg,
        int dpi,
        long originalBytes,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var storageFile = await StorageFile.GetFileFromPathAsync(inputPath);
        var pdfDoc = await WinPdfDocument.LoadFromFileAsync(storageFile);
        var pageCount = (int)pdfDoc.PageCount;
        var width = Math.Max(3, pageCount.ToString(CultureInfo.InvariantCulture).Length);
        var ext = isJpeg ? ".jpg" : ".png";
        var encoderId = isJpeg ? BitmapEncoder.JpegEncoderId : BitmapEncoder.PngEncoderId;
        var scale = dpi / 96.0;
        long totalOut = 0;

        for (var i = 0; i < pageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var page = pdfDoc.GetPage((uint)i);
            var targetWidth = Math.Max(1u, (uint)Math.Round(page.Size.Width * scale));
            var targetHeight = Math.Max(1u, (uint)Math.Round(page.Size.Height * scale));
            var renderOptions = new PdfPageRenderOptions
            {
                DestinationWidth = targetWidth,
                DestinationHeight = targetHeight,
                BitmapEncoderId = encoderId,
                BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255),
            };

            var pageFile = Path.Combine(outputFolder, $"{stem}_page_{(i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(width, '0')}{ext}");
            await using (var fs = new FileStream(pageFile, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var ras = fs.AsRandomAccessStream())
            {
                await page.RenderToStreamAsync(ras, renderOptions);
                await ras.FlushAsync();
            }

            totalOut += new FileInfo(pageFile).Length;
            progress?.Report((i + 1) / (double)pageCount);
        }

        return ToolExecutionResult.Ok(
            outputFolder,
            originalBytes,
            totalOut);
    }

    private static int ParseDpi(string choice) => choice switch
    {
        "Standard (150 DPI)" => 150,
        "Print (300 DPI)" => 300,
        _ => 200,
    };
}
