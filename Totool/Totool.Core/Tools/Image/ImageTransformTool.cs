using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using Totool.Core.Abstractions;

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
        var ext = Path.GetExtension(inputPath);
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

        var actions = ParseActions(options);
        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.15);

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        ApplyTransforms(image, actions);
        progress?.Report(0.6);

        var ext = Path.GetExtension(outputPath);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = Path.GetExtension(inputPath);
        }

        var encoder = ImageToolHelpers.CreateEncoder(ext, 95);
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

        var actions = ParseActions(options);
        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        image.Mutate(ctx =>
        {
            if (image.Width > 420 || image.Height > 420)
            {
                ctx.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(420, 420) });
            }
        });
        ApplyTransforms(image, actions);

        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(image, cancellationToken: cancellationToken).ConfigureAwait(false);
        var summary = actions.Length == 0
            ? "Original orientation — click a button above"
            : string.Join(" → ", actions);

        return new ToolPreviewResult
        {
            SummaryText = summary,
            PreviewImageBytes = thumbBytes,
        };
    }

    private static string[] ParseActions(IReadOnlyDictionary<string, object?> options)
    {
        var raw = ToolOptionHelper.GetString(options, "actions", string.Empty);
        return string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static void ApplyTransforms(SixLabors.ImageSharp.Image image, string[] actions)
    {
        if (actions.Length == 0)
        {
            return;
        }

        image.Mutate(ctx =>
        {
            foreach (var action in actions)
            {
                switch (action)
                {
                    case RotateLeft:
                        ctx.Rotate(RotateMode.Rotate270);
                        break;
                    case RotateRight:
                        ctx.Rotate(RotateMode.Rotate90);
                        break;
                    case FlipHorizontal:
                        ctx.Flip(FlipMode.Horizontal);
                        break;
                    case FlipVertical:
                        ctx.Flip(FlipMode.Vertical);
                        break;
                }
            }
        });
    }
}
