using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Image;

public sealed class ImageResizeTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "image.resize";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Resize";
    public string Description => "Scale image dimensions by preset or custom width/height.";
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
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
                "Custom Dimensions",
            ],
        },
        new()
        {
            Id = "maxWidth",
            Label = "Width (px)",
            Kind = ToolOptionKind.Text,
            DefaultValue = "1920",
            GroupKey = "customSize",
            VisibleWhen = opts => ToolOptionHelper.GetString(opts, "preset", string.Empty) == "Custom Dimensions",
        },
        new()
        {
            Id = "maxHeight",
            Label = "Height (px)",
            Kind = ToolOptionKind.Text,
            DefaultValue = "1080",
            GroupKey = "customSize",
            VisibleWhen = opts => ToolOptionHelper.GetString(opts, "preset", string.Empty) == "Custom Dimensions",
        },
        new()
        {
            Id = "keepAspect",
            Label = "Keep aspect ratio",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = true,
            VisibleWhen = opts => ToolOptionHelper.GetString(opts, "preset", string.Empty) == "Custom Dimensions",
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var ext = Path.GetExtension(inputPath);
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

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.1);

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        ApplyResize(image, options);
        progress?.Report(0.55);

        var ext = Path.GetExtension(outputPath);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = Path.GetExtension(inputPath);
        }

        var encoder = ImageToolHelpers.CreateEncoder(ext, 92);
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

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var origW = image.Width;
        var origH = image.Height;
        ApplyResize(image, options);

        var encoder = ImageToolHelpers.CreateEncoder(Path.GetExtension(inputPath), 92);
        using var ms = new MemoryStream();
        await image.SaveAsync(ms, encoder, cancellationToken).ConfigureAwait(false);
        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(image, cancellationToken: cancellationToken).ConfigureAwait(false);

        return new ToolPreviewResult
        {
            SummaryText = $"{origW} × {origH} → {image.Width} × {image.Height}  •  Est. {ImageToolHelpers.FormatBytes(ms.Length)}",
            PreviewImageBytes = thumbBytes,
        };
    }

    private static void ApplyResize(SixLabors.ImageSharp.Image image, IReadOnlyDictionary<string, object?> options)
    {
        var preset = ToolOptionHelper.GetString(options, "preset", "50% (Half Size)");
        var customWidth = Math.Max(1, ToolOptionHelper.GetInt(options, "maxWidth", 1920));
        var customHeight = Math.Max(1, ToolOptionHelper.GetInt(options, "maxHeight", 1080));
        var keepAspect = preset != "Custom Dimensions" || ToolOptionHelper.GetBool(options, "keepAspect", true);

        var (targetW, targetH) = preset switch
        {
            "50% (Half Size)" => (Math.Max(1, image.Width / 2), Math.Max(1, image.Height / 2)),
            "25% (Quarter Size)" => (Math.Max(1, image.Width / 4), Math.Max(1, image.Height / 4)),
            "Max 1920px (1080p)" => (1920, 1920),
            "Max 1280px (720p)" => (1280, 1280),
            "Max 800px (Web)" => (800, 800),
            _ => (customWidth, customHeight),
        };

        image.Mutate(ctx => ctx.Resize(new ResizeOptions
        {
            Mode = keepAspect ? ResizeMode.Max : ResizeMode.Stretch,
            Size = new Size(targetW, targetH),
        }));
    }
}
