using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;
using Windows.Graphics.Imaging;

namespace Totool.Core.Tools.Image;

public sealed class ImageTransformTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "image.transform";

    private const string RotateLeft = "↺ Rotate Left";
    private const string RotateRight = "↻ Rotate Right";
    private const string FlipHorizontal = "⇆ Flip Horizontal";
    private const string FlipVertical = "⇅ Flip Vertical";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Rotate / Flip";
    public string Description => "Rotate left/right or flip vertically/horizontally.";
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "actions",
            Label = "Click to Rotate or Flip",
            Kind = ToolOptionKind.ActionSequence,
            DefaultValue = string.Empty,
            Choices =
            [
                RotateLeft,
                RotateRight,
                FlipHorizontal,
                FlipVertical,
            ],
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var ext = ImageToolHelpers.ResolveFormatPreservingExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_rotated{ext}"));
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

        var actions = ParseActions(options);
        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.15);

        using var source = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
        using var transformed = await ApplyTransformsAsync(source, actions, cancellationToken).ConfigureAwait(false);
        progress?.Report(0.6);

        var ext = Path.GetExtension(outputPath);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = Path.GetExtension(inputPath);
        }

        var encoded = await ImageToolHelpers.EncodeAsync(transformed, ext, 95, cancellationToken).ConfigureAwait(false);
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

        var actions = ParseActions(options);
        using var source = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);

        SoftwareBitmap working = source;
        SoftwareBitmap? downscaled = null;
        if (source.PixelWidth > 420 || source.PixelHeight > 420)
        {
            var scale = Math.Min(420.0 / source.PixelWidth, 420.0 / source.PixelHeight);
            downscaled = await ImageToolHelpers.TransformAsync(
                source,
                (uint)Math.Max(1, Math.Round(source.PixelWidth * scale)),
                (uint)Math.Max(1, Math.Round(source.PixelHeight * scale)),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            working = downscaled;
        }

        try
        {
            using var transformed = await ApplyTransformsAsync(working, actions, cancellationToken).ConfigureAwait(false);
            var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(transformed, cancellationToken).ConfigureAwait(false);
            var summary = actions.Length == 0
                ? "Original orientation — click a button above"
                : string.Join(" → ", actions);

            return new ToolPreviewResult
            {
                SummaryText = summary,
                PreviewImageBytes = thumbBytes,
            };
        }
        finally
        {
            downscaled?.Dispose();
        }
    }

    private static string[] ParseActions(IReadOnlyDictionary<string, object?> options)
    {
        var raw = ToolOptionHelper.GetString(options, "actions", string.Empty);
        return string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static async Task<SoftwareBitmap> ApplyTransformsAsync(
        SoftwareBitmap source,
        string[] actions,
        CancellationToken cancellationToken)
    {
        SoftwareBitmap current = await ImageToolHelpers.TransformAsync(source, cancellationToken: cancellationToken).ConfigureAwait(false);
        foreach (var action in actions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (rot, flip) = action switch
            {
                RotateLeft => (BitmapRotation.Clockwise270Degrees, BitmapFlip.None),
                RotateRight => (BitmapRotation.Clockwise90Degrees, BitmapFlip.None),
                FlipHorizontal => (BitmapRotation.None, BitmapFlip.Horizontal),
                FlipVertical => (BitmapRotation.None, BitmapFlip.Vertical),
                _ => (BitmapRotation.None, BitmapFlip.None),
            };

            if (rot != BitmapRotation.None || flip != BitmapFlip.None)
            {
                var next = await ImageToolHelpers.TransformAsync(current, rotation: rot, flip: flip, cancellationToken: cancellationToken).ConfigureAwait(false);
                current.Dispose();
                current = next;
            }
        }
        return current;
    }
}
