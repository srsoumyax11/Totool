using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Image;

public sealed class ImageStripMetadataTool : ITool, IToolPreview, IBatchTool, IMetadataInspector
{
    public const string ToolId = "image.strip";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Strip Metadata";
    public string Description => "Inspect and remove EXIF, GPS location, camera info, IPTC, and XMP metadata.";
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } = [];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var ext = Path.GetExtension(inputPath);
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

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var items = new List<MetadataItem>();

        if (image.Metadata.ExifProfile is { } exif)
        {
            foreach (var val in exif.Values)
            {
                var tagName = val.Tag.ToString();
                items.Add(new MetadataItem
                {
                    Key = $"exif.tag:{tagName}",
                    Label = tagName,
                    ValuePreview = FormatExifValue(val.GetValue()),
                });
            }
        }

        if (image.Metadata.IptcProfile is not null)
        {
            items.Add(new MetadataItem
            {
                Key = "iptc",
                Label = "IPTC Profile",
                ValuePreview = "Copyright / caption tags",
            });
        }

        if (image.Metadata.XmpProfile is not null)
        {
            items.Add(new MetadataItem
            {
                Key = "xmp",
                Label = "XMP Profile",
                ValuePreview = "Adobe / editing history",
            });
        }

        return items;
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

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.15);

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var removeKeysRaw = ToolOptionHelper.GetString(options, "__removeMetadataKeys", string.Empty);

        if (!options.ContainsKey("__removeMetadataKeys"))
        {
            ImageToolHelpers.StripMetadata(image);
        }
        else if (!string.IsNullOrWhiteSpace(removeKeysRaw))
        {
            var removeKeys = removeKeysRaw
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (removeKeys.Contains("iptc"))
            {
                image.Metadata.IptcProfile = null;
            }
            if (removeKeys.Contains("xmp"))
            {
                image.Metadata.XmpProfile = null;
            }
            if (image.Metadata.ExifProfile is { } exif)
            {
                var toRemove = exif.Values
                    .Where(v => removeKeys.Contains($"exif.tag:{v.Tag}"))
                    .Select(v => v.Tag)
                    .Distinct()
                    .ToList();

                if (toRemove.Count >= exif.Values.Count)
                {
                    image.Metadata.ExifProfile = null;
                }
                else
                {
                    foreach (var tag in toRemove)
                    {
                        exif.RemoveValue(tag);
                    }
                }
            }
        }

        progress?.Report(0.55);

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

        using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(image, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new ToolPreviewResult
        {
            PreviewImageBytes = thumbBytes,
        };
    }

    private static string FormatExifValue(object? raw)
    {
        if (raw is null)
        {
            return "(empty)";
        }

        string formatted;
        if (raw is string s)
        {
            formatted = s.Trim();
        }
        else if (raw is byte[] bytes)
        {
            formatted = $"({bytes.Length} bytes)";
        }
        else if (raw is IEnumerable enumerable)
        {
            var parts = new List<string>();
            foreach (var item in enumerable)
            {
                parts.Add(item?.ToString() ?? string.Empty);
                if (parts.Count >= 6)
                {
                    break;
                }
            }
            formatted = string.Join(", ", parts);
        }
        else
        {
            formatted = raw.ToString() ?? string.Empty;
        }

        return formatted.Length > 70 ? $"{formatted[..67]}..." : formatted;
    }
}
