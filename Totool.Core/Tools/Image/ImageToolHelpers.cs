using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Totool.Core.Tools.Image;

internal static class ImageToolHelpers
{
    private const int WincodecErrComponentNotFound = unchecked((int)0x88982F50);

    public const string DecodeOnlyOverwriteErrorMessage =
        "This format (such as HEIC, PSD, RAW, ICO, JFIF, or SVG) cannot be overwritten in-place; save as a new file instead.";

    public static readonly IReadOnlyList<string> SupportedExtensions =
    [
        ".png", ".jpg", ".jpeg", ".jfif", ".bmp", ".tiff", ".tif", ".gif", ".heic", ".heif", ".ico", ".svg",
        .. MagickCodecHelper.RegisteredExtensions,
    ];

    public static bool IsDecodeOnlyExtension(string? extension) =>
        extension?.ToLowerInvariant() is ".heic" or ".heif" or ".ico" or ".jfif" or ".svg"
        || MagickCodecHelper.IsMagickDecodeOnlyExtension(extension);

    public static string ResolveFormatPreservingExtension(string inputPath)
    {
        var ext = Path.GetExtension(inputPath);
        if (ext?.ToLowerInvariant() is ".ico" or ".svg")
        {
            return ".png";
        }

        if (MagickCodecHelper.GetDecodeOnlyFallbackExtension(ext) is { } fallback)
        {
            return fallback;
        }

        return IsDecodeOnlyExtension(ext) ? ".jpg" : ext ?? ".png";
    }

    public static string ResolveOutputExtension(string inputPath, string formatChoice) =>
        formatChoice.ToUpperInvariant() switch
        {
            "JPEG" or "JPG" => ".jpg",
            "PNG" => ".png",
            "WEBP" => ".webp",
            "AVIF" => ".avif",
            "JXL" => ".jxl",
            "TGA" => ".tga",
            "BMP" => ".bmp",
            "TIFF" => ".tiff",
            "GIF" => ".gif",
            "ICO" => ".ico",
            _ => ResolveFormatPreservingExtension(inputPath).ToLowerInvariant() switch
            {
                ".bmp" or ".tiff" or ".tif" or ".heic" or ".heif" or ".jfif" => ".jpg",
                var ext => ext,
            },
        };

    public static Guid GetEncoderId(string extension) =>
        extension.ToLowerInvariant() switch
        {
            ".png" => BitmapEncoder.PngEncoderId,
            ".bmp" => BitmapEncoder.BmpEncoderId,
            ".tiff" or ".tif" => BitmapEncoder.TiffEncoderId,
            ".gif" => BitmapEncoder.GifEncoderId,
            _ => BitmapEncoder.JpegEncoderId,
        };

    public static async Task<BitmapDecoder> OpenDecoderAsync(
        IRandomAccessStream ras,
        string? fileExtension = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await BitmapDecoder.CreateAsync(ras).AsTask(cancellationToken).ConfigureAwait(false);
        }
        catch (COMException ex) when (ex.HResult == WincodecErrComponentNotFound)
        {
            var msg = string.Equals(fileExtension, ".avif", StringComparison.OrdinalIgnoreCase)
                ? "AVIF images require Microsoft's free 'AV1 Video Extension' from the Microsoft Store to decode."
                : "This image format requires Microsoft's free 'HEIF Image Extensions' from the Microsoft Store to decode.";
            throw new InvalidOperationException(msg, ex);
        }
    }

    public static async Task<(int Width, int Height)> IdentifyDimensionsAsync(
        string inputPath,
        CancellationToken cancellationToken = default)
    {
        var ext = Path.GetExtension(inputPath);
        if (string.Equals(ext, ".svg", StringComparison.OrdinalIgnoreCase))
        {
            return SvgRasterizer.GetRasterDimensions(inputPath);
        }

        if (MagickCodecHelper.IsMagickHandledExtension(ext))
        {
            return MagickCodecHelper.IdentifyDimensions(inputPath);
        }

        await using var fs = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var ras = fs.AsRandomAccessStream();
        var decoder = await OpenDecoderAsync(ras, ext, cancellationToken).ConfigureAwait(false);
        var frame = await SelectBestFrameAsync(decoder, ext, cancellationToken).ConfigureAwait(false);
        return frame is not null
            ? ((int)frame.PixelWidth, (int)frame.PixelHeight)
            : ((int)decoder.PixelWidth, (int)decoder.PixelHeight);
    }

    public static Task<SoftwareBitmap> LoadSoftwareBitmapAsync(
        string inputPath,
        CancellationToken cancellationToken = default) =>
        LoadSoftwareBitmapAsync(inputPath, SvgRasterizer.DefaultMaxDimension, cancellationToken);

    public static async Task<SoftwareBitmap> LoadSoftwareBitmapAsync(
        string inputPath,
        int maxSvgDimension,
        CancellationToken cancellationToken = default)
    {
        var ext = Path.GetExtension(inputPath);
        if (string.Equals(ext, ".svg", StringComparison.OrdinalIgnoreCase))
        {
            return await SvgRasterizer.LoadAsSoftwareBitmapAsync(inputPath, maxSvgDimension, cancellationToken)
                .ConfigureAwait(false);
        }

        if (MagickCodecHelper.IsMagickHandledExtension(ext))
        {
            return await MagickCodecHelper.LoadAsSoftwareBitmapAsync(inputPath, cancellationToken)
                .ConfigureAwait(false);
        }

        await using var fs = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var ras = fs.AsRandomAccessStream();
        var decoder = await OpenDecoderAsync(ras, ext, cancellationToken).ConfigureAwait(false);
        var frame = await SelectBestFrameAsync(decoder, ext, cancellationToken).ConfigureAwait(false);
        var transform = new BitmapTransform();

        return frame is not null
            ? await frame.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied,
                    transform,
                    ExifOrientationMode.RespectExifOrientation,
                    ColorManagementMode.ColorManageToSRgb)
                .AsTask(cancellationToken).ConfigureAwait(false)
            : await decoder.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied,
                    transform,
                    ExifOrientationMode.RespectExifOrientation,
                    ColorManagementMode.ColorManageToSRgb)
                .AsTask(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<BitmapFrame?> SelectBestFrameAsync(
        BitmapDecoder decoder,
        string? extension,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(extension, ".ico", StringComparison.OrdinalIgnoreCase) || decoder.FrameCount <= 1)
        {
            return null;
        }

        BitmapFrame? best = null;
        uint bestWidth = 0;
        for (uint i = 0; i < decoder.FrameCount; i++)
        {
            var candidate = await decoder.GetFrameAsync(i).AsTask(cancellationToken).ConfigureAwait(false);
            if (candidate.PixelWidth >= bestWidth)
            {
                best = candidate;
                bestWidth = candidate.PixelWidth;
            }
        }

        return best;
    }

    public static Task<SoftwareBitmap> LoadSoftwareBitmapAsync(
        byte[] rawBytes,
        CancellationToken cancellationToken = default) =>
        LoadSoftwareBitmapAsync(rawBytes, null, cancellationToken);

    public static async Task<SoftwareBitmap> LoadSoftwareBitmapAsync(
        byte[] rawBytes,
        string? formatHintExtension,
        CancellationToken cancellationToken = default)
    {
        if (MagickCodecHelper.IsMagickHandledExtension(formatHintExtension))
        {
            return await MagickCodecHelper.LoadAsSoftwareBitmapAsync(rawBytes, formatHintExtension, cancellationToken)
                .ConfigureAwait(false);
        }

        try
        {
            using var ms = new MemoryStream(rawBytes, writable: false);
            using var ras = ms.AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(ras).AsTask(cancellationToken).ConfigureAwait(false);
            return await decoder.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied,
                    new BitmapTransform(),
                    ExifOrientationMode.RespectExifOrientation,
                    ColorManagementMode.ColorManageToSRgb)
                .AsTask(cancellationToken).ConfigureAwait(false);
        }
        catch (COMException)
        {
            return await MagickCodecHelper.LoadAsSoftwareBitmapAsync(rawBytes, formatHintExtension, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public static async Task<byte[]> EncodeAsync(
        SoftwareBitmap bitmap,
        string extension,
        int quality = 90,
        CancellationToken cancellationToken = default)
    {
        if (MagickCodecHelper.IsMagickEncodedExtension(extension))
        {
            return await MagickCodecHelper.EncodeFromSoftwareBitmapAsync(bitmap, extension, quality, cancellationToken)
                .ConfigureAwait(false);
        }

        var encoderId = GetEncoderId(extension);
        using var ras = new InMemoryRandomAccessStream();

        BitmapEncoder encoder;
        if (encoderId == BitmapEncoder.JpegEncoderId)
        {
            var props = new BitmapPropertySet
            {
                ["ImageQuality"] = new BitmapTypedValue(Math.Clamp(quality, 1, 100) / 100.0f, Windows.Foundation.PropertyType.Single),
            };
            encoder = await BitmapEncoder.CreateAsync(encoderId, ras, props).AsTask(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            encoder = await BitmapEncoder.CreateAsync(encoderId, ras).AsTask(cancellationToken).ConfigureAwait(false);
        }

        SoftwareBitmap? opaque = null;
        try
        {
            if (encoderId == BitmapEncoder.JpegEncoderId && bitmap.BitmapAlphaMode != BitmapAlphaMode.Ignore)
            {
                opaque = CompositeOnWhite(bitmap);
                encoder.SetSoftwareBitmap(opaque);
            }
            else
            {
                encoder.SetSoftwareBitmap(bitmap);
            }

            await encoder.FlushAsync().AsTask(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            opaque?.Dispose();
        }

        using var stream = ras.AsStreamForRead();
        stream.Position = 0;
        using var ms = new MemoryStream((int)ras.Size);
        await stream.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);
        return ms.ToArray();
    }

    public static async Task<SoftwareBitmap> TransformAsync(
        SoftwareBitmap source,
        uint? scaledWidth = null,
        uint? scaledHeight = null,
        BitmapRotation rotation = BitmapRotation.None,
        BitmapFlip flip = BitmapFlip.None,
        BitmapBounds? bounds = null,
        CancellationToken cancellationToken = default)
    {
        using var ras = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras).AsTask(cancellationToken).ConfigureAwait(false);
        encoder.SetSoftwareBitmap(source);
        await encoder.FlushAsync().AsTask(cancellationToken).ConfigureAwait(false);

        ras.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(ras).AsTask(cancellationToken).ConfigureAwait(false);
        var transform = new BitmapTransform
        {
            InterpolationMode = BitmapInterpolationMode.Fant,
            Rotation = rotation,
            Flip = flip,
        };
        if (scaledWidth.HasValue && scaledHeight.HasValue)
        {
            transform.ScaledWidth = Math.Max(1u, scaledWidth.Value);
            transform.ScaledHeight = Math.Max(1u, scaledHeight.Value);
        }
        if (bounds.HasValue)
        {
            transform.Bounds = bounds.Value;
        }

        return await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            transform,
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage).AsTask(cancellationToken).ConfigureAwait(false);
    }

    public static SoftwareBitmap CompositeOnWhite(SoftwareBitmap source)
    {
        SoftwareBitmap? converted = null;
        var premul = source;
        if (source.BitmapPixelFormat != BitmapPixelFormat.Bgra8
            || source.BitmapAlphaMode != BitmapAlphaMode.Premultiplied)
        {
            converted = SoftwareBitmap.Convert(source, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            premul = converted;
        }

        try
        {
            var w = premul.PixelWidth;
            var h = premul.PixelHeight;
            var pixels = new byte[4 * w * h];
            premul.CopyToBuffer(pixels.AsBuffer());

            for (var i = 0; i < pixels.Length; i += 4)
            {
                var a = pixels[i + 3];
                if (a == 255)
                {
                    continue;
                }

                // Source is Bgra8 Premultiplied: out = src_premul + (255 - a)
                var invA = 255 - a;
                pixels[i] = (byte)Math.Min(255, pixels[i] + invA);
                pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] + invA);
                pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] + invA);
                pixels[i + 3] = 255;
            }

            return SoftwareBitmap.CreateCopyFromBuffer(
                pixels.AsBuffer(),
                BitmapPixelFormat.Bgra8,
                w,
                h,
                BitmapAlphaMode.Ignore);
        }
        finally
        {
            converted?.Dispose();
        }
    }

    public static SoftwareBitmap ToGrayscale(SoftwareBitmap source)
    {
        var w = source.PixelWidth;
        var h = source.PixelHeight;
        var pixels = new byte[4 * w * h];
        source.CopyToBuffer(pixels.AsBuffer());

        for (var i = 0; i < pixels.Length; i += 4)
        {
            var gray = (byte)Math.Clamp((int)Math.Round(0.114 * pixels[i] + 0.587 * pixels[i + 1] + 0.299 * pixels[i + 2]), 0, 255);
            pixels[i] = gray;
            pixels[i + 1] = gray;
            pixels[i + 2] = gray;
        }

        return SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            w,
            h,
            source.BitmapAlphaMode);
    }

    public static async Task<byte[]> EncodeThumbnailAsync(
        SoftwareBitmap image,
        CancellationToken cancellationToken = default)
    {
        var w = image.PixelWidth;
        var h = image.PixelHeight;
        if (w > 420 || h > 420)
        {
            var scale = Math.Min(420.0 / w, 420.0 / h);
            var targetW = Math.Max(1u, (uint)Math.Round(w * scale));
            var targetH = Math.Max(1u, (uint)Math.Round(h * scale));
            using var resized = await TransformAsync(image, targetW, targetH, cancellationToken: cancellationToken).ConfigureAwait(false);
            return await EncodeAsync(resized, ".png", 90, cancellationToken).ConfigureAwait(false);
        }

        return await EncodeAsync(image, ".png", 90, cancellationToken).ConfigureAwait(false);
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

    public static Task<ToolExecutionResult> RunPerFileBatchAsync(
        ITool tool,
        IReadOnlyList<string> inputPaths,
        string outputFolder,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress,
        CancellationToken cancellationToken) =>
        BatchToolHelper.RunPerFileBatchAsync(tool, inputPaths, outputFolder, options, progress, cancellationToken);
}
