using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Image;

public sealed class ImageCropTool : ITool, IToolPreview
{
    public const string ToolId = "image.crop";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Crop";
    public string Description => "Center-crop an image to a standard aspect ratio or trim margins.";

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "aspect",
            Label = "Crop Mode",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "1:1 (Square)",
            Choices =
            [
                "1:1 (Square)",
                "16:9 (Widescreen)",
                "9:16 (Portrait)",
                "4:3 (Classic)",
                "3:2 (Photo)",
                "Trim 10% Margins",
            ],
        },
        new()
        {
            Id = "quality",
            Label = "Quality",
            Kind = ToolOptionKind.Slider,
            DefaultValue = 95,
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
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_cropped{ext}"));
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

        var aspect = ToolOptionHelper.GetString(options, "aspect", "1:1 (Square)");
        var quality = Math.Clamp(ToolOptionHelper.GetInt(options, "quality", 95), 10, 100);
        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.15);

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var rect = ComputeCenterCrop(image.Width, image.Height, aspect);
        image.Mutate(ctx => ctx.Crop(rect));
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

        var aspect = ToolOptionHelper.GetString(options, "aspect", "1:1 (Square)");
        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var origW = image.Width;
        var origH = image.Height;
        var rect = ComputeCenterCrop(origW, origH, aspect);
        image.Mutate(ctx => ctx.Crop(rect));

        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(image, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new ToolPreviewResult
        {
            SummaryText = $"{origW} × {origH} → {image.Width} × {image.Height}",
            PreviewImageBytes = thumbBytes,
        };
    }

    private static Rectangle ComputeCenterCrop(int width, int height, string mode)
    {
        if (mode == "Trim 10% Margins")
        {
            var cw = Math.Max(1, (int)(width * 0.8));
            var ch = Math.Max(1, (int)(height * 0.8));
            return new Rectangle((width - cw) / 2, (height - ch) / 2, cw, ch);
        }

        var targetRatio = mode switch
        {
            "16:9 (Widescreen)" => 16.0 / 9.0,
            "9:16 (Portrait)" => 9.0 / 16.0,
            "4:3 (Classic)" => 4.0 / 3.0,
            "3:2 (Photo)" => 3.0 / 2.0,
            _ => 1.0,
        };

        var currentRatio = (double)width / height;
        int cropW, cropH;
        if (currentRatio > targetRatio)
        {
            cropH = height;
            cropW = Math.Max(1, (int)Math.Round(height * targetRatio));
        }
        else
        {
            cropW = width;
            cropH = Math.Max(1, (int)Math.Round(width / targetRatio));
        }

        return new Rectangle((width - cropW) / 2, (height - cropH) / 2, cropW, cropH);
    }
}
