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

internal static class MagickCodecHelper
{
    public static bool IsMagickEncodedExtension(string? extension) =>
        extension?.ToLowerInvariant() is ".webp" or ".avif";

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
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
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
                image.Format = string.Equals(extension, ".avif", StringComparison.OrdinalIgnoreCase)
                    ? MagickFormat.Avif
                    : MagickFormat.WebP;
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
