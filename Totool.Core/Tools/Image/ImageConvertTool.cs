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
    public string Description => "Convert image to PNG, JPEG, BMP, TIFF, or GIF.";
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
            Choices = ["PNG", "JPEG", "BMP", "TIFF", "GIF"],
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
            VisibleWhen = opts => ToolOptionHelper.GetString(opts, "format", "PNG") == "JPEG",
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

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.1);

        using var image = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
        progress?.Report(0.45);

        var targetExt = ImageToolHelpers.ResolveOutputExtension(inputPath, formatChoice);
        var encoded = await ImageToolHelpers.EncodeAsync(image, targetExt, quality, cancellationToken).ConfigureAwait(false);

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
        var quality = Math.Clamp(ToolOptionHelper.GetInt(options, "quality", 90), 10, 100);
        var targetExt = ImageToolHelpers.ResolveOutputExtension(inputPath, formatChoice);

        using var image = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var encoded = await ImageToolHelpers.EncodeAsync(image, targetExt, quality, cancellationToken).ConfigureAwait(false);

        using var decodedPreview = await ImageToolHelpers.LoadSoftwareBitmapAsync(encoded, cancellationToken).ConfigureAwait(false);
        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(decodedPreview, cancellationToken).ConfigureAwait(false);

        return new ToolPreviewResult
        {
            SummaryText = $"{formatChoice} • Est. {ImageToolHelpers.FormatBytes(encoded.Length)}",
            PreviewImageBytes = thumbBytes,
        };
    }
}
