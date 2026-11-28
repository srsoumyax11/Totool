using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Image;

public sealed class ImageConvertTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "image.convert";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Convert Format";
    public string Description => "Convert image to PNG, JPEG, WebP, or GIF.";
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
            Choices = ["PNG", "JPEG", "WebP", "GIF"],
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
            VisibleWhen = opts =>
            {
                var fmt = ToolOptionHelper.GetString(opts, "format", "PNG");
                return fmt is "JPEG" or "WebP";
            },
        },
        new()
        {
            Id = "stripMetadata",
            Label = "Remove location & camera info (EXIF)",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = false,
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

        var formatChoice = ToolOptionHelper.GetString(options, "format", "PNG");
        var quality = Math.Clamp(ToolOptionHelper.GetInt(options, "quality", 90), 10, 100);
        var stripMetadata = ToolOptionHelper.GetBool(options, "stripMetadata", false);

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.1);

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        progress?.Report(0.45);

        if (stripMetadata)
        {
            ImageToolHelpers.StripMetadata(image);
        }

        var targetExt = ImageToolHelpers.ResolveOutputExtension(inputPath, formatChoice);
        var encoder = ImageToolHelpers.CreateEncoder(targetExt, quality);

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

        var formatChoice = ToolOptionHelper.GetString(options, "format", "PNG");
        var quality = Math.Clamp(ToolOptionHelper.GetInt(options, "quality", 90), 10, 100);
        var stripMetadata = ToolOptionHelper.GetBool(options, "stripMetadata", false);

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        if (stripMetadata)
        {
            ImageToolHelpers.StripMetadata(image);
        }

        var targetExt = ImageToolHelpers.ResolveOutputExtension(inputPath, formatChoice);
        var encoder = ImageToolHelpers.CreateEncoder(targetExt, quality);
        using var ms = new MemoryStream();
        await image.SaveAsync(ms, encoder, cancellationToken).ConfigureAwait(false);
        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(image, cancellationToken: cancellationToken).ConfigureAwait(false);

        return new ToolPreviewResult
        {
            SummaryText = $"{formatChoice} ({image.Width} × {image.Height})  •  Est. {ImageToolHelpers.FormatBytes(ms.Length)}",
            PreviewImageBytes = thumbBytes,
        };
    }
}
