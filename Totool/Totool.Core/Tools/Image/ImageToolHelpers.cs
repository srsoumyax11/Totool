using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Tiff;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Processing.Processors.Quantization;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Image;

internal static class ImageToolHelpers
{
    public static readonly IReadOnlyList<string> SupportedExtensions =
    [
        ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tiff", ".tif", ".gif",
    ];

    public static string ResolveOutputExtension(string inputPath, string formatChoice) =>
        formatChoice.ToUpperInvariant() switch
        {
            "JPEG" or "JPG" => ".jpg",
            "WEBP" => ".webp",
            "PNG" => ".png",
            "BMP" => ".bmp",
            "TIFF" => ".tiff",
            "GIF" => ".gif",
            _ => Path.GetExtension(inputPath).ToLowerInvariant() switch
            {
                ".bmp" or ".tiff" or ".tif" => ".jpg",
                var ext => ext,
            },
        };

    public static IImageEncoder CreateEncoder(string extension, int quality, bool quantizePng = false) =>
        extension.ToLowerInvariant() switch
        {
            ".webp" => new WebpEncoder
            {
                Quality = quality,
                FileFormat = WebpFileFormatType.Lossy,
            },
            ".png" => quantizePng
                ? new PngEncoder
                {
                    CompressionLevel = PngCompressionLevel.BestCompression,
                    ColorType = PngColorType.Palette,
                    Quantizer = new WuQuantizer(new QuantizerOptions { MaxColors = Math.Clamp(quality * 256 / 100, 16, 256) }),
                }
                : new PngEncoder
                {
                    CompressionLevel = PngCompressionLevel.BestCompression,
                },
            ".bmp" => new BmpEncoder(),
            ".tiff" or ".tif" => new TiffEncoder(),
            ".gif" => new GifEncoder(),
            _ => new JpegEncoder
            {
                Quality = quality,
            },
        };

    public static void StripMetadata(SixLabors.ImageSharp.Image image)
    {
        image.Metadata.ExifProfile = null;
        image.Metadata.IptcProfile = null;
        image.Metadata.XmpProfile = null;
    }

    public static async Task<byte[]> EncodeThumbnailAsync(
        SixLabors.ImageSharp.Image image,
        IImageEncoder? previewEncoder = null,
        CancellationToken cancellationToken = default)
    {
        using var thumb = image.Clone(ctx =>
        {
            if (image.Width > 420 || image.Height > 420)
            {
                ctx.Resize(new ResizeOptions
                {
                    Mode = ResizeMode.Max,
                    Size = new Size(420, 420),
                });
            }
        });

        using var ms = new MemoryStream();
        await thumb.SaveAsPngAsync(ms, cancellationToken).ConfigureAwait(false);
        return ms.ToArray();
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.##} {units[unit]}";
    }

    public static async Task<Abstractions.ToolExecutionResult> RunPerFileBatchAsync(
        Abstractions.ITool tool,
        IReadOnlyList<string> inputPaths,
        string outputFolder,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        if (inputPaths.Count == 0)
        {
            return Abstractions.ToolExecutionResult.Fail("No input files selected.");
        }

        var overwrite = ToolOptionHelper.GetBool(options, "__overwrite", false);
        long totalOrig = 0;
        long totalOut = 0;
        string? lastOut = null;

        for (var i = 0; i < inputPaths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = inputPaths[i];
            if (!File.Exists(input))
            {
                continue;
            }

            string targetPath;
            if (overwrite)
            {
                targetPath = input;
            }
            else
            {
                var defaultName = Path.GetFileName(tool.GetDefaultOutputPath(input, options));
                targetPath = Abstractions.OutputPathHelper.GetUniqueFilePath(Path.Combine(outputFolder, defaultName));
            }

            var res = await tool.ExecuteAsync(input, targetPath, options, null, cancellationToken).ConfigureAwait(false);
            if (!res.Success)
            {
                return res;
            }

            totalOrig += res.OriginalBytes;
            totalOut += res.OutputBytes;
            lastOut = res.OutputPath;
            progress?.Report((i + 1) / (double)inputPaths.Count);
        }

        return Abstractions.ToolExecutionResult.Ok(lastOut ?? outputFolder, totalOrig, totalOut);
    }
}
