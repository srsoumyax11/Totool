using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;
using Windows.Graphics.Imaging;

namespace Totool.Core.Tools.Image;

public sealed class ImageCompressTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "image.compress";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Compress";
    public string Description => "Reduce image file size with smart presets, custom quality, or a target KB/MB size.";
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "quality",
            Label = "Quality",
            Kind = ToolOptionKind.Slider,
            DefaultValue = 78,
            Min = 10,
            Max = 100,
            Step = 2,
            ShowQualityZones = true,
        },
        new()
        {
            Id = "targetSizeValue",
            Label = "Target Size (Optional)",
            Kind = ToolOptionKind.Text,
            DefaultValue = string.Empty,
            Description = "Auto (or enter max size, e.g. 200)",
            GroupKey = "targetSize",
        },
        new()
        {
            Id = "targetSizeUnit",
            Label = "Unit",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "KB",
            Choices = ["KB", "MB"],
            GroupKey = "targetSize",
        },
        new()
        {
            Id = "stripMetadata",
            Label = "Remove location & camera info (EXIF)",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = true,
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var ext = ImageToolHelpers.ResolveOutputExtension(inputPath, "Keep Original");
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_compressed{ext}"));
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

        var originalBytes = new FileInfo(inputPath).Length;
        var isTargetMode = IsTargetSizeMode(options);
        if (isTargetMode && !TryResolveTargetBytes(options, out var targetBytes))
        {
            return ToolExecutionResult.Fail("Please enter a valid target size greater than 0 (e.g. 200 KB or 1.5 MB).");
        }

        var outputExt = Path.GetExtension(outputPath);
        if (ImageToolHelpers.IsDecodeOnlyExtension(outputExt))
        {
            return ToolExecutionResult.Fail(ImageToolHelpers.DecodeOnlyOverwriteErrorMessage);
        }

        var targetExt = !string.IsNullOrWhiteSpace(outputExt)
            ? outputExt.ToLowerInvariant()
            : ImageToolHelpers.ResolveOutputExtension(inputPath, "Keep Original");

        progress?.Report(0.1);
        using var image = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var origW = (uint)image.PixelWidth;
        var origH = (uint)image.PixelHeight;
        progress?.Report(0.35);

        byte[]? encodedBytes = null;
        string? notice = null;
        if (isTargetMode)
        {
            TryResolveTargetBytes(options, out targetBytes);
            if (originalBytes > targetBytes)
            {
                var targetResult = await EncodeToTargetSizeAsync(image, targetExt, targetBytes, cancellationToken).ConfigureAwait(false);
                encodedBytes = targetResult.Bytes;
                if (targetResult.WasResized && encodedBytes.Length < originalBytes)
                {
                    notice = $"Resized from {origW}×{origH} to {targetResult.Width}×{targetResult.Height} to meet target size";
                }
            }
        }
        else
        {
            var quality = ResolveQuality(options);
            encodedBytes = await ImageToolHelpers.EncodeAsync(image, targetExt, quality, cancellationToken).ConfigureAwait(false);
        }

        progress?.Report(0.8);

        long outputBytes;
        if (encodedBytes is null || encodedBytes.Length >= originalBytes)
        {
            notice = null;
            // Never-Grow Guard: keep original bytes rather than writing a larger file.
            if (!string.Equals(Path.GetFullPath(inputPath), Path.GetFullPath(outputPath), StringComparison.OrdinalIgnoreCase))
            {
                outputBytes = await ToolOptionHelper.WriteAtomicAsync(
                    outputPath,
                    async stream =>
                    {
                        await using var src = File.OpenRead(inputPath);
                        await src.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
                    },
                    cancellationToken).ConfigureAwait(false);
            }
            else
            {
                outputBytes = originalBytes;
            }
        }
        else
        {
            outputBytes = await ToolOptionHelper.WriteAtomicAsync(
                outputPath,
                stream => stream.WriteAsync(encodedBytes, cancellationToken).AsTask(),
                cancellationToken).ConfigureAwait(false);
        }

        progress?.Report(1.0);
        return ToolExecutionResult.Ok(outputPath, originalBytes, outputBytes, notice);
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

        var originalBytes = new FileInfo(inputPath).Length;
        var isTargetMode = IsTargetSizeMode(options);
        if (isTargetMode && !TryResolveTargetBytes(options, out _))
        {
            return new ToolPreviewResult { SummaryText = "Enter a valid target size (> 0)" };
        }

        using var image = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
        var targetExt = ImageToolHelpers.ResolveOutputExtension(inputPath, "Keep Original");

        byte[] encodedBytes;
        string summary;
        if (isTargetMode && TryResolveTargetBytes(options, out var targetBytes))
        {
            if (originalBytes <= targetBytes)
            {
                return new ToolPreviewResult
                {
                    SummaryText = $"Already under {ImageToolHelpers.FormatBytes(targetBytes)} ({ImageToolHelpers.FormatBytes(originalBytes)})",
                };
            }

            var targetResult = await EncodeToTargetSizeAsync(image, targetExt, targetBytes, cancellationToken).ConfigureAwait(false);
            encodedBytes = targetResult.Bytes;
            var estBytes = Math.Min(encodedBytes.Length, originalBytes);
            var pct = originalBytes > 0 ? (1.0 - (double)estBytes / originalBytes) * 100.0 : 0.0;
            var resizeTag = targetResult.WasResized
                ? $" • Resized to {targetResult.Width}×{targetResult.Height} for target"
                : string.Empty;
            summary = encodedBytes.Length <= targetBytes
                ? $"Est. {ImageToolHelpers.FormatBytes(estBytes)} ({pct:F0}% smaller){resizeTag}"
                : $"Closest: {ImageToolHelpers.FormatBytes(estBytes)} ({pct:F0}% smaller){resizeTag}";
        }
        else
        {
            var quality = ResolveQuality(options);
            encodedBytes = await ImageToolHelpers.EncodeAsync(image, targetExt, quality, cancellationToken).ConfigureAwait(false);
            var estBytes = encodedBytes.Length;
            var pct = originalBytes > 0 ? (1.0 - (double)estBytes / originalBytes) * 100.0 : 0.0;
            summary = estBytes >= originalBytes
                ? "Already optimal — lower Quality to shrink"
                : $"Est. {ImageToolHelpers.FormatBytes(estBytes)} ({pct:F0}% smaller)";
        }

        using var decodedPreview = await ImageToolHelpers.LoadSoftwareBitmapAsync(encodedBytes, targetExt, cancellationToken).ConfigureAwait(false);
        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(decodedPreview, cancellationToken).ConfigureAwait(false);

        return new ToolPreviewResult
        {
            SummaryText = summary,
            PreviewImageBytes = thumbBytes,
        };
    }

    private static async Task<(byte[] Bytes, uint Width, uint Height, bool WasResized)> EncodeToTargetSizeAsync(
        SoftwareBitmap image,
        string targetExt,
        long targetBytes,
        CancellationToken cancellationToken)
    {
        var origW = (uint)image.PixelWidth;
        var origH = (uint)image.PixelHeight;
        int low = 10, high = 95;
        byte[]? bestUnder = null;
        byte[]? smallestOverall = null;
        uint bestWidth = origW;
        uint bestHeight = origH;
        var bestResized = false;

        while (low <= high)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mid = (low + high) / 2;
            var candidate = await ImageToolHelpers.EncodeAsync(image, targetExt, mid, cancellationToken).ConfigureAwait(false);

            if (smallestOverall is null || candidate.Length < smallestOverall.Length)
            {
                smallestOverall = candidate;
            }

            if (candidate.Length <= targetBytes)
            {
                bestUnder = candidate;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        if (bestUnder is not null)
        {
            return (bestUnder, origW, origH, false);
        }

        var currentBytes = smallestOverall!.Length;
        double scale = 1.0;

        for (var attempt = 0; attempt < 5; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ratio = Math.Sqrt(targetBytes / (double)Math.Max(1, currentBytes)) * 0.90;
            scale *= Math.Clamp(ratio, 0.25, 0.85);

            var newWidth = (uint)Math.Max(16, (int)Math.Round(origW * scale));
            var newHeight = (uint)Math.Max(16, (int)Math.Round(origH * scale));

            using var resized = await ImageToolHelpers.TransformAsync(image, newWidth, newHeight, cancellationToken: cancellationToken).ConfigureAwait(false);
            var qualityForScale = attempt == 0 ? 55 : attempt == 1 ? 35 : 18;
            var candidate = await ImageToolHelpers.EncodeAsync(resized, targetExt, qualityForScale, cancellationToken).ConfigureAwait(false);

            if (candidate.Length < smallestOverall.Length)
            {
                smallestOverall = candidate;
                bestWidth = newWidth;
                bestHeight = newHeight;
                bestResized = true;
            }

            if (candidate.Length <= targetBytes)
            {
                return (candidate, newWidth, newHeight, true);
            }

            currentBytes = candidate.Length;
            if (newWidth <= 16 && newHeight <= 16)
            {
                break;
            }
        }

        return (smallestOverall, bestWidth, bestHeight, bestResized);
    }

    private static bool IsTargetSizeMode(IReadOnlyDictionary<string, object?> options)
    {
        if (options.TryGetValue("mode", out var modeVal)
            && string.Equals(modeVal?.ToString(), "Target File Size", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return options.TryGetValue("targetSizeValue", out var raw)
            && !string.IsNullOrWhiteSpace(raw?.ToString());
    }

    private static bool TryResolveTargetBytes(IReadOnlyDictionary<string, object?> options, out long targetBytes)
    {
        targetBytes = 0;
        var raw = ToolOptionHelper.GetString(options, "targetSizeValue", "200").Trim().Replace(',', '.');
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var val)
            || double.IsNaN(val)
            || double.IsInfinity(val)
            || val <= 0)
        {
            return false;
        }

        var unit = ToolOptionHelper.GetString(options, "targetSizeUnit", "KB");
        var multiplier = string.Equals(unit, "MB", StringComparison.OrdinalIgnoreCase)
            ? 1024.0 * 1024.0
            : 1024.0;

        targetBytes = Math.Max(1024L, (long)Math.Round(val * multiplier));
        return true;
    }

    private static int ResolveQuality(IReadOnlyDictionary<string, object?> options) =>
        Math.Clamp(ToolOptionHelper.GetInt(options, "quality", 78), 10, 100);
}
