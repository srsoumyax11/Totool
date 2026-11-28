using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Image;

public sealed class ImageFilterTool : ITool, IToolPreview
{
    public const string ToolId = "image.filter";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Apply Filter";
    public string Description => "Apply grayscale, sepia, blur, sharpen, or invert effects.";

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "filter",
            Label = "Effect",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "Grayscale",
            Choices =
            [
                "Grayscale",
                "Sepia",
                "Invert",
                "Blur (Soft)",
                "Blur (Strong)",
                "Sharpen",
                "Black & White",
            ],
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
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var ext = Path.GetExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_filtered{ext}"));
    }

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

        var filter = ToolOptionHelper.GetString(options, "filter", "Grayscale");
        var quality = Math.Clamp(ToolOptionHelper.GetInt(options, "quality", 90), 10, 100);
        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.15);

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        image.Mutate(ctx =>
        {
            switch (filter)
            {
                case "Sepia":
                    ctx.Sepia();
                    break;
                case "Invert":
                    ctx.Invert();
                    break;
                case "Blur (Soft)":
                    ctx.GaussianBlur(3f);
                    break;
                case "Blur (Strong)":
                    ctx.GaussianBlur(10f);
                    break;
                case "Sharpen":
                    ctx.GaussianSharpen(2f);
                    break;
                case "Black & White":
                    ctx.BinaryThreshold(0.5f);
                    break;
                default:
                    ctx.Grayscale();
                    break;
            }
        });
        progress?.Report(0.6);

        var ext = Path.GetExtension(outputPath);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = Path.GetExtension(inputPath);
        }

        var encoder = ImageToolHelpers.CreateEncoder(ext, quality);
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

        var filter = ToolOptionHelper.GetString(options, "filter", "Grayscale");
        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        image.Mutate(ctx =>
        {
            if (image.Width > 420 || image.Height > 420)
            {
                ctx.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(420, 420) });
            }

            switch (filter)
            {
                case "Sepia": ctx.Sepia(); break;
                case "Invert": ctx.Invert(); break;
                case "Blur (Soft)": ctx.GaussianBlur(3f); break;
                case "Blur (Strong)": ctx.GaussianBlur(10f); break;
                case "Sharpen": ctx.GaussianSharpen(2f); break;
                case "Black & White": ctx.BinaryThreshold(0.5f); break;
                default: ctx.Grayscale(); break;
            }
        });

        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(image, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new ToolPreviewResult
        {
            SummaryText = $"Effect: {filter}",
            PreviewImageBytes = thumbBytes,
        };
    }
}
