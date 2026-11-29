using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using Totool.Core.Abstractions;
using Totool.Core.Tools.Image;
using Windows.Graphics.Imaging;

namespace Totool.Core.Tools.Pdf;

public sealed class PdfCompressTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "pdf.compress";

    public string Id => ToolId;
    public string Category => "PDF";
    public string Name => "Compress";
    public string Description => "Compress PDF streams and downsample embedded images.";
    public bool CombinesToSingleFile => false;
    public bool HasVisualPreview => false;

    public IReadOnlyList<string> SupportedExtensions { get; } = [".pdf"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "preset",
            Label = "Compression Level",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "Balanced (Recommended)",
            Choices =
            [
                "Light (High Quality)",
                "Balanced (Recommended)",
                "Max Compression (Smallest)",
                "Custom",
            ],
        },
        new()
        {
            Id = "quality",
            Label = "Embedded Image Quality",
            Kind = ToolOptionKind.Slider,
            DefaultValue = 65,
            Min = 15,
            Max = 95,
            Step = 5,
            SyncWithDropdownId = "preset",
            CustomChoiceName = "Custom",
            PresetValues = new Dictionary<string, int>
            {
                ["Light (High Quality)"] = 85,
                ["Balanced (Recommended)"] = 65,
                ["Max Compression (Smallest)"] = 45,
            },
        },
        new()
        {
            Id = "downsampleImages",
            Label = "Re-compress embedded images",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = true,
        },
        new()
        {
            Id = "grayscale",
            Label = "Convert embedded images to grayscale",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = false,
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_compressed.pdf"));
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
        progress?.Report(0.1);

        using var document = CompressToDocument(inputPath, options, progress, cancellationToken);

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

        var originalBytes = new FileInfo(inputPath).Length;
        using var document = CompressToDocument(inputPath, options, null, cancellationToken);
        using var ms = new MemoryStream();
        document.Save(ms, closeStream: false);

        var estBytes = ms.Length;
        var pct = originalBytes > 0 ? (1.0 - (double)estBytes / originalBytes) * 100.0 : 0.0;
        var delta = pct >= 0 ? $"{pct:F0}% smaller" : $"{Math.Abs(pct):F0}% larger";

        return Task.FromResult<ToolPreviewResult?>(new ToolPreviewResult
        {
            SummaryText = $"Est. {ImageToolHelpers.FormatBytes(estBytes)} ({delta})",
        });
    }

    private static PdfDocument CompressToDocument(
        string inputPath,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var jpegQuality = Math.Clamp(ToolOptionHelper.GetInt(options, "quality", 65), 15, 95);
        var downsample = ToolOptionHelper.GetBool(options, "downsampleImages", true);
        var grayscale = ToolOptionHelper.GetBool(options, "grayscale", false);
        var maxDimension = jpegQuality >= 80 ? 2400 : jpegQuality <= 50 ? 1100 : 1600;

        var document = PdfToolHelpers.OpenDocument(inputPath, PdfDocumentOpenMode.Modify);
        document.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        document.Options.UseFlateDecoderForJpegImages = PdfUseFlateDecoderForJpegImages.Never;
        document.Options.CompressContentStreams = true;
        document.Options.NoCompression = false;

        if (downsample)
        {
            var totalPages = Math.Max(1, document.PageCount);
            for (var i = 0; i < document.PageCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RecompressPageImages(document.Pages[i], jpegQuality, maxDimension, grayscale);
                progress?.Report(0.15 + 0.7 * ((i + 1) / (double)totalPages));
            }
        }

        return document;
    }

    private static void RecompressPageImages(PdfPage page, int jpegQuality, int maxDimension, bool grayscale)
    {
        var resources = page.Elements.GetDictionary("/Resources");
        var xObjects = resources?.Elements.GetDictionary("/XObject");
        if (xObjects is null)
        {
            return;
        }

        foreach (var name in xObjects.Elements.Keys)
        {
            var item = xObjects.Elements[name];
            if (item is PdfReference reference)
            {
                item = reference.Value;
            }

            if (item is not PdfDictionary dict
                || dict.Elements.GetName("/Subtype") != "/Image"
                || dict.Stream is null
                || dict.Elements.GetName("/Filter") != "/DCTDecode")
            {
                continue;
            }

            var rawBytes = dict.Stream.Value;
            if (rawBytes is null || rawBytes.Length == 0)
            {
                continue;
            }

            try
            {
                using var loaded = ImageToolHelpers.LoadSoftwareBitmapAsync(rawBytes).GetAwaiter().GetResult();
                SoftwareBitmap working = loaded;
                SoftwareBitmap? resized = null;
                SoftwareBitmap? grayed = null;

                try
                {
                    if (working.PixelWidth > maxDimension || working.PixelHeight > maxDimension)
                    {
                        var scale = Math.Min(maxDimension / (double)working.PixelWidth, maxDimension / (double)working.PixelHeight);
                        resized = ImageToolHelpers.TransformAsync(
                            working,
                            (uint)Math.Max(1, Math.Round(working.PixelWidth * scale)),
                            (uint)Math.Max(1, Math.Round(working.PixelHeight * scale))).GetAwaiter().GetResult();
                        working = resized;
                    }

                    if (grayscale)
                    {
                        grayed = ImageToolHelpers.ToGrayscale(working);
                        working = grayed;
                    }

                    var reencoded = ImageToolHelpers.EncodeAsync(working, ".jpg", jpegQuality).GetAwaiter().GetResult();
                    if (reencoded.Length < rawBytes.Length)
                    {
                        dict.Stream.Value = reencoded;
                        dict.Elements.SetInteger("/Width", working.PixelWidth);
                        dict.Elements.SetInteger("/Height", working.PixelHeight);
                        dict.Elements.SetInteger("/Length", reencoded.Length);
                        dict.Elements.SetName("/Filter", "/DCTDecode");
                        // EncodeAsync always produces a 3-channel RGB/YCbCr JPEG; keep /ColorSpace in sync
                        // so CMYK or grayscale source tags do not corrupt rendering.
                        dict.Elements.SetName("/ColorSpace", "/DeviceRGB");
                        dict.Elements.SetInteger("/BitsPerComponent", 8);
                        dict.Elements.Remove("/DecodeParms");
                        dict.Elements.Remove("/Decode");
                    }
                }
                finally
                {
                    grayed?.Dispose();
                    resized?.Dispose();
                }
            }
            catch
            {
                // Preserve original image stream if decoding fails for an exotic JPEG variant
            }
        }
    }
}
