using System;
using System.Collections.Generic;
using System.Globalization;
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
    public string Description => "Compress PDF streams and embedded images, or target a specific KB/MB file size.";
    public bool CombinesToSingleFile => false;
    public bool HasVisualPreview => false;

    public IReadOnlyList<string> SupportedExtensions { get; } = [".pdf"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "mode",
            Label = "Compression Mode",
            Kind = ToolOptionKind.Segmented,
            DefaultValue = "Quality & Presets",
            Choices = ["Quality & Presets", "Target File Size"],
        },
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
            VisibleWhen = opts => !IsTargetSizeMode(opts),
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
            VisibleWhen = opts => !IsTargetSizeMode(opts),
        },
        new()
        {
            Id = "downsampleImages",
            Label = "Re-compress embedded images",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = true,
            VisibleWhen = opts => !IsTargetSizeMode(opts),
        },
        new()
        {
            Id = "targetSizeValue",
            Label = "Target Size",
            Kind = ToolOptionKind.Text,
            DefaultValue = "500",
            GroupKey = "targetSize",
            VisibleWhen = IsTargetSizeMode,
        },
        new()
        {
            Id = "targetSizeUnit",
            Label = "Unit",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "KB",
            Choices = ["KB", "MB"],
            GroupKey = "targetSize",
            VisibleWhen = IsTargetSizeMode,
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
        var isTargetMode = IsTargetSizeMode(options);
        if (isTargetMode && !TryResolveTargetBytes(options, out var targetBytes))
        {
            return ToolExecutionResult.Fail("Please enter a valid target size greater than 0 (e.g. 500 KB or 1.5 MB).");
        }

        progress?.Report(0.1);
        byte[]? compressedBytes = null;

        if (isTargetMode)
        {
            TryResolveTargetBytes(options, out targetBytes);
            if (originalBytes > targetBytes)
            {
                var inputBytes = await File.ReadAllBytesAsync(inputPath, cancellationToken).ConfigureAwait(false);
                var grayscale = ToolOptionHelper.GetBool(options, "grayscale", false);
                compressedBytes = CompressToTargetSize(inputBytes, targetBytes, grayscale, progress, cancellationToken);
            }
        }
        else
        {
            using var document = CompressToDocument(inputPath, options, progress, cancellationToken);
            using var ms = new MemoryStream();
            document.Save(ms, closeStream: false);
            compressedBytes = ms.ToArray();
        }

        progress?.Report(0.9);

        long outputBytes;
        if (compressedBytes is null || compressedBytes.Length >= originalBytes)
        {
            // Never-Grow Guard: preserve original bytes rather than writing a larger PDF.
            if (!string.Equals(Path.GetFullPath(inputPath), Path.GetFullPath(outputPath), StringComparison.OrdinalIgnoreCase))
            {
                outputBytes = await ToolOptionHelper.WriteAtomicAsync(
                    outputPath,
                    async stream =>
                    {
                        await using var src = File.OpenRead(inputPath);
                        await src.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
                    },
                    cancellationToken).ConfigureAwait(false);
            }
            else
            {
                outputBytes = originalBytes;
            }
        }
        else
        {
            outputBytes = await ToolOptionHelper.WriteAtomicAsync(
                outputPath,
                stream => stream.WriteAsync(compressedBytes, cancellationToken).AsTask(),
                cancellationToken).ConfigureAwait(false);
        }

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
        if (IsTargetSizeMode(options))
        {
            if (!TryResolveTargetBytes(options, out var targetBytes))
            {
                return Task.FromResult<ToolPreviewResult?>(new ToolPreviewResult
                {
                    SummaryText = "Enter a valid target size (> 0)",
                });
            }

            var targetSummary = originalBytes <= targetBytes
                ? $"Already under {ImageToolHelpers.FormatBytes(targetBytes)} ({ImageToolHelpers.FormatBytes(originalBytes)})"
                : $"Target: ≤ {ImageToolHelpers.FormatBytes(targetBytes)} (currently {ImageToolHelpers.FormatBytes(originalBytes)})";

            return Task.FromResult<ToolPreviewResult?>(new ToolPreviewResult
            {
                SummaryText = targetSummary,
            });
        }

        using var document = CompressToDocument(inputPath, options, null, cancellationToken);
        using var ms = new MemoryStream();
        document.Save(ms, closeStream: false);

        var estBytes = Math.Min(ms.Length, originalBytes);
        var pct = originalBytes > 0 ? (1.0 - (double)estBytes / originalBytes) * 100.0 : 0.0;
        var delta = ms.Length >= originalBytes ? "already optimal" : $"{pct:F0}% smaller";

        return Task.FromResult<ToolPreviewResult?>(new ToolPreviewResult
        {
            SummaryText = $"Est. {ImageToolHelpers.FormatBytes(estBytes)} ({delta})",
        });
    }

    private static byte[] CompressToTargetSize(
        byte[] inputBytes,
        long targetBytes,
        bool grayscale,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        byte[]? bestUnder = null;
        byte[]? smallestOverall = null;

        // First pass: check quality binary search on original PDF bytes (no generational JPEG loss)
        int low = 15, high = 95;
        var step = 0;

        while (low <= high)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mid = (low + high) / 2;
            var maxDim = mid >= 80 ? 2400 : mid <= 45 ? 1100 : 1600;
            var (candidate, jpegCount) = CompressPass(inputBytes, mid, maxDim, grayscale, cancellationToken);

            if (smallestOverall is null || candidate.Length < smallestOverall.Length)
            {
                smallestOverall = candidate;
            }

            if (candidate.Length <= targetBytes)
            {
                bestUnder = candidate;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }

            step++;
            progress?.Report(Math.Min(0.65, 0.15 + step * 0.07));

            // Text/vector-only PDFs have no JPEG streams to binary-search.
            if (jpegCount == 0)
            {
                return smallestOverall;
            }
        }

        if (bestUnder is not null)
        {
            return bestUnder;
        }

        // Progressive downscaling if quality 15 still exceeds targetBytes
        int[] fallbackDims = [1100, 800, 600];
        int[] fallbackQualities = [30, 22, 15];

        for (var i = 0; i < fallbackDims.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (candidate, _) = CompressPass(inputBytes, fallbackQualities[i], fallbackDims[i], grayscale, cancellationToken);

            if (candidate.Length < smallestOverall!.Length)
            {
                smallestOverall = candidate;
            }

            if (candidate.Length <= targetBytes)
            {
                return candidate;
            }

            progress?.Report(0.65 + (i + 1) * 0.08);
        }

        return smallestOverall!;
    }

    private static (byte[] Bytes, int JpegCount) CompressPass(
        byte[] inputBytes,
        int jpegQuality,
        int maxDimension,
        bool grayscale,
        CancellationToken cancellationToken)
    {
        using var inputStream = new MemoryStream(inputBytes, writable: false);
        using var document = PdfToolHelpers.OpenDocument(inputStream, PdfDocumentOpenMode.Modify);
        ConfigureDocumentCompression(document);

        var jpegCount = 0;
        for (var i = 0; i < document.PageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            jpegCount += RecompressPageImages(document.Pages[i], jpegQuality, maxDimension, grayscale);
        }

        using var outStream = new MemoryStream();
        document.Save(outStream, closeStream: false);
        return (outStream.ToArray(), jpegCount);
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
        ConfigureDocumentCompression(document);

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

    private static void ConfigureDocumentCompression(PdfDocument document)
    {
        document.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        document.Options.UseFlateDecoderForJpegImages = PdfUseFlateDecoderForJpegImages.Never;
        document.Options.CompressContentStreams = true;
        document.Options.NoCompression = false;
    }

    private static int RecompressPageImages(PdfPage page, int jpegQuality, int maxDimension, bool grayscale)
    {
        var resources = page.Elements.GetDictionary("/Resources");
        var xObjects = resources?.Elements.GetDictionary("/XObject");
        if (xObjects is null)
        {
            return 0;
        }

        var jpegCount = 0;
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

            jpegCount++;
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

        return jpegCount;
    }

    private static bool IsTargetSizeMode(IReadOnlyDictionary<string, object?> options) =>
        string.Equals(
            ToolOptionHelper.GetString(options, "mode", "Quality & Presets"),
            "Target File Size",
            StringComparison.OrdinalIgnoreCase);

    private static bool TryResolveTargetBytes(IReadOnlyDictionary<string, object?> options, out long targetBytes)
    {
        targetBytes = 0;
        var raw = ToolOptionHelper.GetString(options, "targetSizeValue", "500").Trim().Replace(',', '.');
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var val)
            || double.IsNaN(val)
            || double.IsInfinity(val)
            || val <= 0)
        {
            return false;
        }

        var unit = ToolOptionHelper.GetString(options, "targetSizeUnit", "KB");
        var multiplier = string.Equals(unit, "MB", StringComparison.OrdinalIgnoreCase)
            ? 1024.0 * 1024.0
            : 1024.0;

        targetBytes = Math.Max(1024L, (long)Math.Round(val * multiplier));
        return true;
    }
}
