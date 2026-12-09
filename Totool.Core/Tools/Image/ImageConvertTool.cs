using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;
using Windows.Graphics.Imaging;

namespace Totool.Core.Tools.Image;

public sealed class ImageConvertTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "image.convert";

    private static readonly int[] DefaultIcoSizes = [16, 32, 48, 256];

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Convert Format";
    public string Description => "Convert image to PNG, JPEG, WebP, AVIF, JXL, BMP, TIFF, GIF, TGA, or ICO with optional resizing.";
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "format",
            Label = "Target Format",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "PNG",
            Choices = ["PNG", "JPEG", "WEBP", "AVIF", "JXL", "BMP", "TIFF", "GIF", "TGA", "ICO"],
        },
        new()
        {
            Id = "quality",
            Label = "Quality",
            Kind = ToolOptionKind.Slider,
            DefaultValue = 90,
            Min = 10,
            Max = 100,
            Step = 5,
            VisibleWhen = opts => ToolOptionHelper.GetString(opts, "format", "PNG") is "JPEG" or "WEBP" or "AVIF" or "JXL",
        },
        new()
        {
            Id = "resize",
            Label = "Resolution",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "Keep Original Size",
            Choices =
            [
                "Keep Original Size",
                "Max 1920px (1080p)",
                "Max 1280px (720p)",
                "50% (Half Size)",
            ],
            VisibleWhen = opts => ToolOptionHelper.GetString(opts, "format", "PNG") != "ICO",
        },
        new()
        {
            Id = "svgSize",
            Label = "SVG Render Size",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "1024 px (Standard)",
            Choices = ["1024 px (Standard)", "2048 px (High)", "4096 px (4K)"],
            VisibleWhen = opts => ToolOptionHelper.GetBool(opts, "__hasSvg", false),
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var ext = ImageToolHelpers.ResolveOutputExtension(inputPath, ToolOptionHelper.GetString(options, "format", "PNG"));
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}{ext}"));
    }

    public string GetDefaultBatchOutputPath(IReadOnlyList<string> inputPaths, IReadOnlyDictionary<string, object?> options) =>
        Path.GetDirectoryName(inputPaths[0]) ?? string.Empty;

    public Task<ToolExecutionResult> ExecuteBatchAsync(
        IReadOnlyList<string> inputPaths,
        string outputPathOrFolder,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default) =>
        ImageToolHelpers.RunPerFileBatchAsync(this, inputPaths, outputPathOrFolder, options, progress, cancellationToken);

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

        var svgMaxDim = ResolveSvgRenderSize(options);
        using var source = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, svgMaxDim, cancellationToken).ConfigureAwait(false);
        progress?.Report(0.45);

        var (encoded, working) = await ConvertAndEncodeAsync(source, inputPath, options, cancellationToken).ConfigureAwait(false);
        working?.Dispose();

        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPath,
            stream => stream.WriteAsync(encoded, cancellationToken).AsTask(),
            cancellationToken).ConfigureAwait(false);

        progress?.Report(1.0);
        return ToolExecutionResult.Ok(outputPath, originalBytes, outputBytes);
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

        var formatChoice = ToolOptionHelper.GetString(options, "format", "PNG");
        var svgMaxDim = ResolveSvgRenderSize(options);
        using var source = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, svgMaxDim, cancellationToken).ConfigureAwait(false);
        var (encoded, resized) = await ConvertAndEncodeAsync(source, inputPath, options, cancellationToken).ConfigureAwait(false);

        try
        {
            byte[] thumbBytes;
            if (string.Equals(formatChoice, "ICO", StringComparison.OrdinalIgnoreCase))
            {
                thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(source, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var targetExt = ImageToolHelpers.ResolveOutputExtension(inputPath, formatChoice);
                using var decodedPreview = await ImageToolHelpers.LoadSoftwareBitmapAsync(encoded, targetExt, cancellationToken).ConfigureAwait(false);
                thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(decodedPreview, cancellationToken).ConfigureAwait(false);
            }

            return new ToolPreviewResult
            {
                SummaryText = $"{formatChoice} • Est. {ImageToolHelpers.FormatBytes(encoded.Length)}",
                PreviewImageBytes = thumbBytes,
            };
        }
        finally
        {
            resized?.Dispose();
        }
    }

    private static async Task<(byte[] Encoded, SoftwareBitmap? Resized)> ConvertAndEncodeAsync(
        SoftwareBitmap source,
        string inputPath,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken)
    {
        var formatChoice = ToolOptionHelper.GetString(options, "format", "PNG");
        if (string.Equals(formatChoice, "ICO", StringComparison.OrdinalIgnoreCase))
        {
            var icoBytes = await ImageToIcoTool.BuildIcoBytesAsync(source, DefaultIcoSizes, cropSquare: false, cancellationToken)
                .ConfigureAwait(false);
            return (icoBytes, null);
        }

        var quality = Math.Clamp(ToolOptionHelper.GetInt(options, "quality", 90), 10, 100);
        var targetExt = ImageToolHelpers.ResolveOutputExtension(inputPath, formatChoice);
        var resizeChoice = ToolOptionHelper.GetString(options, "resize", "Keep Original Size");

        SoftwareBitmap? resized = null;
        var working = source;
        if (TryGetTargetSize(source.PixelWidth, source.PixelHeight, resizeChoice, out var targetW, out var targetH))
        {
            resized = await ImageToolHelpers.TransformAsync(source, targetW, targetH, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            working = resized;
        }

        var encoded = await ImageToolHelpers.EncodeAsync(working, targetExt, quality, cancellationToken).ConfigureAwait(false);
        return (encoded, resized);
    }

    private static bool TryGetTargetSize(int origW, int origH, string resizeChoice, out uint targetW, out uint targetH)
    {
        targetW = (uint)origW;
        targetH = (uint)origH;

        double scale;
        switch (resizeChoice)
        {
            case "Max 1920px (1080p)":
                scale = Math.Min(1.0, Math.Min(1920.0 / origW, 1920.0 / origH));
                break;
            case "Max 1280px (720p)":
                scale = Math.Min(1.0, Math.Min(1280.0 / origW, 1280.0 / origH));
                break;
            case "50% (Half Size)":
                scale = 0.5;
                break;
            default:
                return false;
        }

        if (scale >= 0.999)
        {
            return false;
        }

        targetW = (uint)Math.Max(1, Math.Round(origW * scale));
        targetH = (uint)Math.Max(1, Math.Round(origH * scale));
        return true;
    }

    private static int ResolveSvgRenderSize(IReadOnlyDictionary<string, object?> options) =>
        ToolOptionHelper.GetString(options, "svgSize", "1024 px (Standard)") switch
        {
            "2048 px (High)" => 2048,
            "4096 px (4K)" => 4096,
            _ => SvgRasterizer.DefaultMaxDimension,
        };
}
