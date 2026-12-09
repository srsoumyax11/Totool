using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;
using Windows.Graphics.Imaging;

namespace Totool.Core.Tools.Image;

public sealed class ImageResizeTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "image.resize";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Resize";
    public string Description => "Scale image dimensions by preset, percentage, or custom width/height.";
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "mode",
            Label = "Resize Mode",
            Kind = ToolOptionKind.Segmented,
            DefaultValue = "Presets & Scale",
            Choices = ["Presets & Scale", "Custom Dimensions"],
        },
        new()
        {
            Id = "preset",
            Label = "Target Size",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "50% (Half Size)",
            Choices =
            [
                "50% (Half Size)",
                "25% (Quarter Size)",
                "Max 1920px (1080p)",
                "Max 1280px (720p)",
                "Max 800px (Web)",
                "Custom %",
            ],
            VisibleWhen = opts => !IsCustomMode(opts),
        },
        new()
        {
            Id = "scalePercent",
            Label = "Scale (%)",
            Kind = ToolOptionKind.Slider,
            DefaultValue = 50,
            Min = 10,
            Max = 200,
            Step = 5,
            SyncWithDropdownId = "preset",
            CustomChoiceName = "Custom %",
            PresetValues = new Dictionary<string, int>
            {
                ["50% (Half Size)"] = 50,
                ["25% (Quarter Size)"] = 25,
            },
            VisibleWhen = opts => !IsCustomMode(opts) && IsPercentagePreset(opts),
        },
        new()
        {
            Id = "maxWidth",
            Label = "Width (px)",
            Kind = ToolOptionKind.Text,
            DefaultValue = "1920",
            GroupKey = "customSize",
            VisibleWhen = IsCustomMode,
        },
        new()
        {
            Id = "maxHeight",
            Label = "Height (px)",
            Kind = ToolOptionKind.Text,
            DefaultValue = "1080",
            GroupKey = "customSize",
            VisibleWhen = IsCustomMode,
        },
        new()
        {
            Id = "keepAspect",
            Label = "Keep aspect ratio",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = true,
            VisibleWhen = IsCustomMode,
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var ext = ImageToolHelpers.ResolveFormatPreservingExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_resized{ext}"));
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

        if (ImageToolHelpers.IsDecodeOnlyExtension(Path.GetExtension(outputPath)))
        {
            return ToolExecutionResult.Fail("HEIC, HEIF, ICO, JFIF, and SVG files cannot be overwritten in-place; save as a new file instead.");
        }

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.1);

        using var source = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var (targetW, targetH) = ResolveTargetDimensions(source.PixelWidth, source.PixelHeight, options);
        using var resized = await ImageToolHelpers.TransformAsync(source, targetW, targetH, cancellationToken: cancellationToken).ConfigureAwait(false);
        progress?.Report(0.55);

        var ext = Path.GetExtension(outputPath);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = Path.GetExtension(inputPath);
        }

        var encoded = await ImageToolHelpers.EncodeAsync(resized, ext, 92, cancellationToken).ConfigureAwait(false);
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

        using var source = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var (targetW, targetH) = ResolveTargetDimensions(source.PixelWidth, source.PixelHeight, options);
        using var resized = await ImageToolHelpers.TransformAsync(source, targetW, targetH, cancellationToken: cancellationToken).ConfigureAwait(false);

        var encoded = await ImageToolHelpers.EncodeAsync(resized, Path.GetExtension(inputPath), 92, cancellationToken).ConfigureAwait(false);
        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(resized, cancellationToken).ConfigureAwait(false);

        return new ToolPreviewResult
        {
            SummaryText = $"{resized.PixelWidth} × {resized.PixelHeight} • Est. {ImageToolHelpers.FormatBytes(encoded.Length)}",
            PreviewImageBytes = thumbBytes,
        };
    }

    private static bool IsCustomMode(IReadOnlyDictionary<string, object?> options) =>
        string.Equals(
            ToolOptionHelper.GetString(options, "mode", "Presets & Scale"),
            "Custom Dimensions",
            StringComparison.OrdinalIgnoreCase);

    private static bool IsPercentagePreset(IReadOnlyDictionary<string, object?> options)
    {
        var preset = ToolOptionHelper.GetString(options, "preset", "50% (Half Size)");
        return preset is "50% (Half Size)" or "25% (Quarter Size)" or "Custom %";
    }

    private static (uint Width, uint Height) ResolveTargetDimensions(
        int origW,
        int origH,
        IReadOnlyDictionary<string, object?> options)
    {
        if (IsCustomMode(options))
        {
            var customW = Math.Max(1, ToolOptionHelper.GetInt(options, "maxWidth", origW));
            var customH = Math.Max(1, ToolOptionHelper.GetInt(options, "maxHeight", origH));
            var keepAspect = ToolOptionHelper.GetBool(options, "keepAspect", true);
            if (!keepAspect)
            {
                return ((uint)customW, (uint)customH);
            }

            var scale = Math.Min(customW / (double)origW, customH / (double)origH);
            return ((uint)Math.Max(1, Math.Round(origW * scale)), (uint)Math.Max(1, Math.Round(origH * scale)));
        }

        var preset = ToolOptionHelper.GetString(options, "preset", "50% (Half Size)");
        if (IsPercentagePreset(options))
        {
            var pct = Math.Clamp(ToolOptionHelper.GetInt(options, "scalePercent", 50), 10, 200);
            var w = Math.Max(1, (int)Math.Round(origW * (pct / 100.0)));
            var h = Math.Max(1, (int)Math.Round(origH * (pct / 100.0)));
            return ((uint)w, (uint)h);
        }

        var maxDim = preset switch
        {
            "Max 1920px (1080p)" => 1920.0,
            "Max 1280px (720p)" => 1280.0,
            _ => 800.0,
        };

        var fitScale = Math.Min(1.0, Math.Min(maxDim / origW, maxDim / origH));
        return ((uint)Math.Max(1, Math.Round(origW * fitScale)), (uint)Math.Max(1, Math.Round(origH * fitScale)));
    }
}
