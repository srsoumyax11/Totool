using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;
using Windows.Graphics.Imaging;

namespace Totool.Core.Tools.Image;

public sealed class ImageStripMetadataTool : ITool, IToolPreview, IBatchTool, IMetadataInspector
{
    public const string ToolId = "image.strip";

    private static readonly (string Key, string Label)[] KnownProperties =
    [
        ("System.Photo.CameraManufacturer", "Camera Make"),
        ("System.Photo.CameraModel", "Camera Model"),
        ("System.Photo.DateTaken", "Date Taken"),
        ("System.GPS.Latitude", "GPS Latitude"),
        ("System.GPS.Longitude", "GPS Longitude"),
        ("System.Author", "Author"),
        ("System.Title", "Title"),
        ("System.Copyright", "Copyright"),
        ("System.ApplicationName", "Software"),
    ];

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Strip Metadata";
    public string Description => "Inspect and remove EXIF, GPS location, camera info, and author metadata.";
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;
    public IReadOnlyList<ToolOptionDescriptor> Options { get; } = [];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var ext = ImageToolHelpers.ResolveFormatPreservingExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_clean{ext}"));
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

    public async Task<IReadOnlyList<MetadataItem>> InspectMetadataAsync(
        string inputPath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return [];
        }

        if (MagickCodecHelper.IsMagickEncodedExtension(Path.GetExtension(inputPath)))
        {
            try
            {
                return MagickCodecHelper.InspectMetadata(inputPath);
            }
            catch
            {
                return [];
            }
        }

        try
        {
            await using var fs = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var ras = fs.AsRandomAccessStream();
            var decoder = await ImageToolHelpers.OpenDecoderAsync(ras, Path.GetExtension(inputPath), cancellationToken).ConfigureAwait(false);
            var props = await decoder.BitmapProperties.GetPropertiesAsync(KnownProperties.Select(p => p.Key))
                .AsTask(cancellationToken).ConfigureAwait(false);

            var items = new List<MetadataItem>();
            foreach (var (key, label) in KnownProperties)
            {
                if (props.TryGetValue(key, out var typed) && typed?.Value is not null)
                {
                    items.Add(new MetadataItem
                    {
                        Key = key,
                        Label = label,
                        ValuePreview = FormatValue(typed.Value),
                    });
                }
            }
            return items;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch
        {
            return [];
        }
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

        if (ImageToolHelpers.IsDecodeOnlyExtension(Path.GetExtension(outputPath)))
        {
            return ToolExecutionResult.Fail("HEIC, HEIF, ICO, JFIF, and SVG files cannot be overwritten in-place; save as a new file instead.");
        }

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.15);

        using var bitmap = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var ext = Path.GetExtension(outputPath);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = Path.GetExtension(inputPath);
        }

        var encoded = await ImageToolHelpers.EncodeAsync(bitmap, ext, 95, cancellationToken).ConfigureAwait(false);
        progress?.Report(0.7);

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

        try
        {
            var items = await InspectMetadataAsync(inputPath, cancellationToken).ConfigureAwait(false);
            var summary = items.Count == 0
                ? "No EXIF/XMP metadata detected"
                : $"{items.Count} metadata tag(s) will be removed";

            return new ToolPreviewResult { SummaryText = summary };
        }
        catch (InvalidOperationException ex)
        {
            return new ToolPreviewResult { SummaryText = ex.Message };
        }
    }

    private static string FormatValue(object value) =>
        value switch
        {
            string s => s.Length > 60 ? s[..60] + "..." : s,
            string[] arr => string.Join(", ", arr),
            double[] darr => string.Join(", ", darr.Select(d => d.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture))),
            _ => value.ToString() ?? string.Empty,
        };
}
