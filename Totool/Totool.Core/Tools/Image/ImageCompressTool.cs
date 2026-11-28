using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Image;

public sealed class ImageCompressTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "image.compress";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Compress";
    public string Description => "Reduce image file size with smart presets or custom quality.";
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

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
            Label = "Custom Quality",
            Kind = ToolOptionKind.Slider,
            DefaultValue = 78,
            Min = 10,
            Max = 100,
            Step = 2,
            VisibleWhen = opts => ToolOptionHelper.GetString(opts, "preset", string.Empty) == "Custom",
        },
        new()
        {
            Id = "stripMetadata",
            Label = "Remove location & camera info (EXIF)",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = true,
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var ext = ImageToolHelpers.ResolveOutputExtension(inputPath, "Keep Original");
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_compressed{ext}"));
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

        var quality = ResolveQuality(options);
        var stripMetadata = ToolOptionHelper.GetBool(options, "stripMetadata", true);

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.1);

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        progress?.Report(0.45);

        if (stripMetadata)
        {
            ImageToolHelpers.StripMetadata(image);
        }

        var targetExt = ImageToolHelpers.ResolveOutputExtension(inputPath, "Keep Original");
        var encoder = ImageToolHelpers.CreateEncoder(targetExt, quality, quantizePng: true);

        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPath,
            stream => image.SaveAsync(stream, encoder, cancellationToken),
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

        var quality = ResolveQuality(options);
        var stripMetadata = ToolOptionHelper.GetBool(options, "stripMetadata", true);
        var originalBytes = new FileInfo(inputPath).Length;

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        if (stripMetadata)
        {
            ImageToolHelpers.StripMetadata(image);
        }

        var targetExt = ImageToolHelpers.ResolveOutputExtension(inputPath, "Keep Original");
        var encoder = ImageToolHelpers.CreateEncoder(targetExt, quality, quantizePng: true);

        using var encodedStream = new MemoryStream();
        await image.SaveAsync(encodedStream, encoder, cancellationToken).ConfigureAwait(false);
        var estBytes = encodedStream.Length;

        var pct = originalBytes > 0 ? (1.0 - (double)estBytes / originalBytes) * 100.0 : 0.0;
        var delta = pct >= 0 ? $"{pct:F0}% smaller" : $"{Math.Abs(pct):F0}% larger";

        encodedStream.Position = 0;
        using var decodedPreview = await SixLabors.ImageSharp.Image.LoadAsync(encodedStream, cancellationToken).ConfigureAwait(false);
        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(decodedPreview, cancellationToken: cancellationToken).ConfigureAwait(false);

        return new ToolPreviewResult
        {
            SummaryText = $"{image.Width} × {image.Height}  •  Est. {ImageToolHelpers.FormatBytes(estBytes)} ({delta})",
            PreviewImageBytes = thumbBytes,
        };
    }

    private static int ResolveQuality(IReadOnlyDictionary<string, object?> options) =>
        ToolOptionHelper.GetString(options, "preset", "Balanced (Recommended)") switch
        {
            "Light (High Quality)" => 90,
            "Max Compression (Smallest)" => 55,
            "Custom" => Math.Clamp(ToolOptionHelper.GetInt(options, "quality", 78), 10, 100),
            _ => 78,
        };
}
