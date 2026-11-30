using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Totool.Core.Abstractions;
using Totool.Core.Tools.Image;

namespace Totool.Core.Tools.Pdf;

public sealed class PdfMergeTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "pdf.merge";

    private static readonly IReadOnlyList<string> AllSupportedExtensions =
        [".pdf", .. ImageToolHelpers.SupportedExtensions];

    public string Id => ToolId;
    public string Category => "PDF";
    public string Name => "Merge PDFs";
    public string Description => "Combine multiple selected PDFs (and images) into a single PDF.";
    public bool CombinesToSingleFile => true;
    public bool RequiresMultipleFiles => true;
    public bool HasVisualPreview => false;

    public IReadOnlyList<string> SupportedExtensions => AllSupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "imagePageSize",
            Label = "Image Page Size",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "Match First PDF (Recommended)",
            Choices =
            [
                "Match First PDF (Recommended)",
                "Fit to Image",
                "A4 Portrait",
                "A4 Landscape",
                "Letter Portrait",
            ],
            VisibleWhen = opts => ToolOptionHelper.GetBool(opts, "__hasImages", false),
        },
        new()
        {
            Id = "imageMargin",
            Label = "Image Margin",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "Small (20 pt)",
            Choices = ["None (0 pt)", "Small (20 pt)", "Medium (40 pt)"],
            VisibleWhen = opts => ToolOptionHelper.GetBool(opts, "__hasImages", false),
        },
    ];

    public bool SupportsSelection(IReadOnlyList<string> inputPaths) =>
        inputPaths.Count >= 2 && inputPaths.Any(IsPdfPath);

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_merged.pdf"));
    }

    public string GetDefaultBatchOutputPath(IReadOnlyList<string> inputPaths, IReadOnlyDictionary<string, object?> options)
    {
        var preferred = inputPaths.FirstOrDefault(IsPdfPath) ?? inputPaths[0];
        return GetDefaultOutputPath(preferred, options);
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
            return ToolExecutionResult.Fail("No files selected.");
        }

        var pageSizeChoice = ToolOptionHelper.GetString(options, "imagePageSize", "Match First PDF (Recommended)");
        var marginPt = PdfToolHelpers.ResolveMarginPoints(ToolOptionHelper.GetString(options, "imageMargin", "Small (20 pt)"));
        var matchPageSize = ResolveFirstPdfPageSize(inputPaths);

        long originalBytes = 0;
        using var output = new PdfDocument();

        for (var i = 0; i < inputPaths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = inputPaths[i];
            if (!File.Exists(path))
            {
                return ToolExecutionResult.Fail($"Input file not found: {path}");
            }

            originalBytes += new FileInfo(path).Length;

            if (IsPdfPath(path))
            {
                using var input = PdfToolHelpers.OpenDocument(path, PdfDocumentOpenMode.Import);
                foreach (var page in input.Pages)
                {
                    output.AddPage(page);
                }
            }
            else
            {
                using var img = await ImageToolHelpers.LoadSoftwareBitmapAsync(path, cancellationToken).ConfigureAwait(false);
                var encodedBytes = await ImageToolHelpers.EncodeAsync(img, ".jpg", 88, cancellationToken).ConfigureAwait(false);
                PdfToolHelpers.AddImagePage(output, encodedBytes, img.PixelWidth, img.PixelHeight, pageSizeChoice, marginPt, matchPageSize);
            }

            progress?.Report(0.8 * ((i + 1) / (double)inputPaths.Count));
        }

        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPathOrFolder,
            stream =>
            {
                output.Save(stream, closeStream: false);
                return Task.CompletedTask;
            },
            cancellationToken).ConfigureAwait(false);

        progress?.Report(1.0);
        return ToolExecutionResult.Ok(outputPathOrFolder, originalBytes, outputBytes);
    }

    public Task<ToolPreviewResult?> GeneratePreviewAsync(
        string inputPath,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default) =>
        GenerateBatchPreviewAsync([inputPath], options, cancellationToken);

    public Task<ToolPreviewResult?> GenerateBatchPreviewAsync(
        IReadOnlyList<string> inputPaths,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default)
    {
        var pdfPages = 0;
        var imageCount = 0;
        foreach (var path in inputPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(path))
            {
                continue;
            }

            if (IsPdfPath(path))
            {
                try
                {
                    using var doc = PdfToolHelpers.OpenDocument(path, PdfDocumentOpenMode.Import);
                    pdfPages += doc.PageCount;
                }
                catch (InvalidOperationException ex)
                {
                    return Task.FromResult<ToolPreviewResult?>(new ToolPreviewResult { SummaryText = ex.Message });
                }
            }
            else
            {
                imageCount++;
            }
        }

        var totalPages = pdfPages + imageCount;
        var summary = imageCount > 0
            ? $"{inputPaths.Count} files  •  {totalPages} pages ({pdfPages} PDF + {imageCount} image)"
            : $"{inputPaths.Count} files  •  {totalPages} pages total";

        return Task.FromResult<ToolPreviewResult?>(new ToolPreviewResult
        {
            SummaryText = summary,
        });
    }

    private static (double WidthPt, double HeightPt)? ResolveFirstPdfPageSize(IReadOnlyList<string> inputPaths)
    {
        var firstPdf = inputPaths.FirstOrDefault(p => IsPdfPath(p) && File.Exists(p));
        if (firstPdf is null)
        {
            return null;
        }

        using var doc = PdfToolHelpers.OpenDocument(firstPdf, PdfDocumentOpenMode.Import);
        if (doc.PageCount == 0)
        {
            return null;
        }

        return PdfToolHelpers.GetEffectivePageSizePoints(doc.Pages[0]);
    }

    private static bool IsPdfPath(string path) =>
        string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);
}
