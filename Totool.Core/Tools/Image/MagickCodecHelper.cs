using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using ImageMagick;
using Totool.Core.Abstractions;
using Windows.Graphics.Imaging;

namespace Totool.Core.Tools.Image;

internal readonly record struct MagickFormatSpec(
    MagickFormat Format,
    bool CanEncode,
    string FallbackExtension = ".png");

internal static class MagickCodecHelper
{
    private static readonly Dictionary<string, MagickFormatSpec> FormatSpecs = new(StringComparer.OrdinalIgnoreCase)
    {
        // Modern web & next-gen
        [".webp"] = new(MagickFormat.WebP, CanEncode: true),
        [".avif"] = new(MagickFormat.Avif, CanEncode: true),
        [".jxl"] = new(MagickFormat.Jxl, CanEncode: true),
        [".apng"] = new(MagickFormat.APng, CanEncode: true),
        [".qoi"] = new(MagickFormat.Qoi, CanEncode: true),

        // Game / UI / Dev textures & bitmaps
        [".tga"] = new(MagickFormat.Tga, CanEncode: true),
        [".dds"] = new(MagickFormat.Dds, CanEncode: true),
        [".ppm"] = new(MagickFormat.Ppm, CanEncode: true),
        [".pgm"] = new(MagickFormat.Pgm, CanEncode: true),
        [".pbm"] = new(MagickFormat.Pbm, CanEncode: true),
        [".pnm"] = new(MagickFormat.Pnm, CanEncode: true),
        [".pam"] = new(MagickFormat.Pam, CanEncode: true),
        [".xbm"] = new(MagickFormat.Xbm, CanEncode: true),
        [".xpm"] = new(MagickFormat.Xpm, CanEncode: true),
        [".wbmp"] = new(MagickFormat.Wbmp, CanEncode: true),

        // Pro / VFX / Archival / Legacy
        [".exr"] = new(MagickFormat.Exr, CanEncode: true),
        [".hdr"] = new(MagickFormat.Hdr, CanEncode: true),
        [".jp2"] = new(MagickFormat.Jp2, CanEncode: true),
        [".j2k"] = new(MagickFormat.J2k, CanEncode: true),
        [".j2c"] = new(MagickFormat.J2c, CanEncode: true),
        [".pcx"] = new(MagickFormat.Pcx, CanEncode: true),
        [".fits"] = new(MagickFormat.Fits, CanEncode: true),
        [".fit"] = new(MagickFormat.Fits, CanEncode: true),
        [".sgi"] = new(MagickFormat.Sgi, CanEncode: true),
        [".ras"] = new(MagickFormat.Ras, CanEncode: true),

        // Layered & Camera RAW (decode-only: never overwrite originals)
        [".psd"] = new(MagickFormat.Psd, CanEncode: false, FallbackExtension: ".png"),
        [".psb"] = new(MagickFormat.Psb, CanEncode: false, FallbackExtension: ".png"),
        [".dng"] = new(MagickFormat.Dng, CanEncode: false, FallbackExtension: ".jpg"),
        [".cr2"] = new(MagickFormat.Cr2, CanEncode: false, FallbackExtension: ".jpg"),
        [".cr3"] = new(MagickFormat.Cr3, CanEncode: false, FallbackExtension: ".jpg"),
        [".nef"] = new(MagickFormat.Nef, CanEncode: false, FallbackExtension: ".jpg"),
        [".arw"] = new(MagickFormat.Arw, CanEncode: false, FallbackExtension: ".jpg"),
        [".raf"] = new(MagickFormat.Raf, CanEncode: false, FallbackExtension: ".jpg"),
        [".orf"] = new(MagickFormat.Orf, CanEncode: false, FallbackExtension: ".jpg"),
        [".rw2"] = new(MagickFormat.Rw2, CanEncode: false, FallbackExtension: ".jpg"),
        [".pef"] = new(MagickFormat.Pef, CanEncode: false, FallbackExtension: ".jpg"),
    };

    public static IEnumerable<string> RegisteredExtensions => FormatSpecs.Keys;

    public static bool IsMagickHandledExtension(string? extension) =>
        extension is not null && FormatSpecs.ContainsKey(extension);

    public static bool IsMagickEncodedExtension(string? extension) =>
        extension is not null
        && FormatSpecs.TryGetValue(extension, out var spec)
        && spec.CanEncode;

    public static bool IsMagickDecodeOnlyExtension(string? extension) =>
        extension is not null
        && FormatSpecs.TryGetValue(extension, out var spec)
        && !spec.CanEncode;

    public static string? GetDecodeOnlyFallbackExtension(string? extension) =>
        extension is not null
        && FormatSpecs.TryGetValue(extension, out var spec)
        && !spec.CanEncode
            ? spec.FallbackExtension
            : null;

    public static (int Width, int Height) IdentifyDimensions(string inputPath)
    {
        var info = new MagickImageInfo(inputPath);
        return ((int)info.Width, (int)info.Height);
    }

    public static Task<SoftwareBitmap> LoadAsSoftwareBitmapAsync(
        string inputPath,
        CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var image = new MagickImage(inputPath);
            return ToSoftwareBitmap(image);
        }, cancellationToken);

    public static Task<SoftwareBitmap> LoadAsSoftwareBitmapAsync(
        byte[] rawBytes,
        CancellationToken cancellationToken = default) =>
        LoadAsSoftwareBitmapAsync(rawBytes, null, cancellationToken);

    public static Task<SoftwareBitmap> LoadAsSoftwareBitmapAsync(
        byte[] rawBytes,
        string? formatHintExtension,
        CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (formatHintExtension is not null && FormatSpecs.TryGetValue(formatHintExtension, out var spec))
            {
                using var hinted = new MagickImage(rawBytes, new MagickReadSettings { Format = spec.Format });
                return ToSoftwareBitmap(hinted);
            }

            using var image = new MagickImage(rawBytes);
            return ToSoftwareBitmap(image);
        }, cancellationToken);

    public static Task<byte[]> EncodeFromSoftwareBitmapAsync(
        SoftwareBitmap bitmap,
        string extension,
        int quality,
        CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!FormatSpecs.TryGetValue(extension, out var spec) || !spec.CanEncode)
            {
                throw new InvalidOperationException($"Format '{extension}' is decode-only and cannot be encoded directly.");
            }

            SoftwareBitmap? straight = null;
            var source = bitmap;
            if (bitmap.BitmapPixelFormat != BitmapPixelFormat.Bgra8
                || bitmap.BitmapAlphaMode == BitmapAlphaMode.Premultiplied)
            {
                var targetAlpha = bitmap.BitmapAlphaMode == BitmapAlphaMode.Ignore
                    ? BitmapAlphaMode.Ignore
                    : BitmapAlphaMode.Straight;
                straight = SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8, targetAlpha);
                source = straight;
            }

            try
            {
                var width = (uint)source.PixelWidth;
                var height = (uint)source.PixelHeight;
                var pixels = new byte[4 * width * height];
                source.CopyToBuffer(pixels.AsBuffer());

                var settings = new MagickReadSettings
                {
                    Width = width,
                    Height = height,
                    Format = MagickFormat.Bgra,
                    Depth = 8,
                };

                using var image = new MagickImage(pixels, settings);
                image.Format = spec.Format;
                image.Quality = (uint)Math.Clamp(quality, 1, 100);
                image.Strip();
                return image.ToByteArray();
            }
            finally
            {
                straight?.Dispose();
            }
        }, cancellationToken);

    public static IReadOnlyList<MetadataItem> InspectMetadata(string inputPath)
    {
        if (!File.Exists(inputPath))
        {
            return [];
        }

        using var image = new MagickImage(inputPath);
        var items = new List<MetadataItem>();
        var exif = image.GetExifProfile();
        if (exif is not null)
        {
            TryAddExif(items, exif, ExifTag.Make, "Camera Make");
            TryAddExif(items, exif, ExifTag.Model, "Camera Model");
            TryAddExif(items, exif, ExifTag.DateTimeOriginal, "Date Taken");
            TryAddExif(items, exif, ExifTag.GPSLatitude, "GPS Latitude");
            TryAddExif(items, exif, ExifTag.GPSLongitude, "GPS Longitude");
            TryAddExif(items, exif, ExifTag.Artist, "Author");
            TryAddExif(items, exif, ExifTag.ImageDescription, "Title");
            TryAddExif(items, exif, ExifTag.Copyright, "Copyright");
            TryAddExif(items, exif, ExifTag.Software, "Software");
        }

        return items;
    }

    private static void TryAddExif<T>(List<MetadataItem> items, IExifProfile exif, ExifTag<T> tag, string label)
    {
        var value = exif.GetValue(tag);
        if (value is not null)
        {
            var text = value.ToString()?.Trim();
            if (!string.IsNullOrWhiteSpace(text))
            {
                items.Add(new MetadataItem
                {
                    Key = tag.ToString(),
                    Label = label,
                    ValuePreview = text,
                });
            }
        }
    }

    private static SoftwareBitmap ToSoftwareBitmap(MagickImage image)
    {
        image.AutoOrient();
        if (image.ColorSpace != ColorSpace.sRGB)
        {
            image.ColorSpace = ColorSpace.sRGB;
        }

        var pixels = image.GetPixels().ToByteArray(PixelMapping.BGRA)
            ?? throw new InvalidOperationException("Failed to read decoded image pixels.");

        var alphaMode = image.HasAlpha ? BitmapAlphaMode.Straight : BitmapAlphaMode.Ignore;
        using var straight = SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            (int)image.Width,
            (int)image.Height,
            alphaMode);

        return SoftwareBitmap.Convert(
            straight,
            BitmapPixelFormat.Bgra8,
            image.HasAlpha ? BitmapAlphaMode.Premultiplied : BitmapAlphaMode.Ignore);
    }
}
