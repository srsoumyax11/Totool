using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Image;

public sealed class ImageToIcoTool : ITool, IToolPreview, IBatchTool
{
    public const string ToolId = "image.toico";

    public string Id => ToolId;
    public string Category => "Image";
    public string Name => "Convert to ICO";
    public string Description => "Create a multi-resolution Windows .ico icon file.";
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<string> SupportedExtensions => ImageToolHelpers.SupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "sizes",
            Label = "Icon Resolutions",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "All Sizes (16, 32, 48, 256)",
            Choices =
            [
                "All Sizes (16, 32, 48, 256)",
                "Standard (16, 32, 48)",
                "Large Icon (256×256)",
            ],
        },
        new()
        {
            Id = "fit",
            Label = "Square Framing",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "Pad Transparent (Keep Ratio)",
            Choices = ["Pad Transparent (Keep Ratio)", "Center Crop Square"],
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}.ico"));
    }

    public string GetDefaultBatchOutputPath(IReadOnlyList<string> inputPaths, IReadOnlyDictionary<string, object?> options) =>
        Path.GetDirectoryName(inputPaths[0]) ?? string.Empty;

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

        var sizesChoice = ToolOptionHelper.GetString(options, "sizes", "All Sizes (16, 32, 48, 256)");
        var fitChoice = ToolOptionHelper.GetString(options, "fit", "Pad Transparent (Keep Ratio)");
        var sizes = ResolveSizes(sizesChoice);
        var cropSquare = fitChoice.StartsWith("Center Crop", StringComparison.OrdinalIgnoreCase);

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.15);

        using var source = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(inputPath, cancellationToken).ConfigureAwait(false);
        var icoBytes = await BuildIcoBytesAsync(source, sizes, cropSquare, cancellationToken).ConfigureAwait(false);
        progress?.Report(0.75);

        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPath,
            stream => stream.WriteAsync(icoBytes, cancellationToken).AsTask(),
            cancellationToken).ConfigureAwait(false);

        progress?.Report(1.0);
        return ToolExecutionResult.Ok(outputPath, originalBytes, outputBytes);
    }

    public Task<ToolExecutionResult> ExecuteBatchAsync(
        IReadOnlyList<string> inputPaths,
        string outputPathOrFolder,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default) =>
        ImageToolHelpers.RunPerFileBatchAsync(this, inputPaths, outputPathOrFolder, options, progress, cancellationToken);

    public async Task<ToolPreviewResult?> GeneratePreviewAsync(
        string inputPath,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return null;
        }

        var sizesChoice = ToolOptionHelper.GetString(options, "sizes", "All Sizes (16, 32, 48, 256)");
        var fitChoice = ToolOptionHelper.GetString(options, "fit", "Pad Transparent (Keep Ratio)");
        var sizes = ResolveSizes(sizesChoice);
        var cropSquare = fitChoice.StartsWith("Center Crop", StringComparison.OrdinalIgnoreCase);

        using var source = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(inputPath, cancellationToken).ConfigureAwait(false);
        var icoBytes = await BuildIcoBytesAsync(source, sizes, cropSquare, cancellationToken).ConfigureAwait(false);

        using var square = CreateSquareVariant(source, Math.Min(256, Math.Max(source.Width, source.Height)), cropSquare);
        var thumbBytes = await ImageToolHelpers.EncodeThumbnailAsync(square, cancellationToken: cancellationToken).ConfigureAwait(false);

        return new ToolPreviewResult
        {
            SummaryText = $"Single .ico ({string.Join(", ", sizes)} px)  •  Est. {ImageToolHelpers.FormatBytes(icoBytes.Length)}",
            PreviewImageBytes = thumbBytes,
        };
    }

    private static int[] ResolveSizes(string choice) =>
        choice switch
        {
            "Standard (16, 32, 48)" => [16, 32, 48],
            "Large Icon (256×256)" => [256],
            _ => [16, 32, 48, 256],
        };

    private static Image<Rgba32> CreateSquareVariant(Image<Rgba32> source, int size, bool cropSquare)
    {
        var mode = cropSquare ? ResizeMode.Crop : ResizeMode.Pad;
        return source.Clone(ctx => ctx.Resize(new ResizeOptions
        {
            Size = new Size(size, size),
            Mode = mode,
            PadColor = Color.Transparent,
        }));
    }

    private static async Task<byte[]> BuildIcoBytesAsync(
        Image<Rgba32> source,
        int[] sizes,
        bool cropSquare,
        CancellationToken cancellationToken)
    {
        var pngEntries = new List<(int Size, byte[] Bytes)>(sizes.Length);
        foreach (var size in sizes)
        {
            using var resized = CreateSquareVariant(source, size, cropSquare);
            using var ms = new MemoryStream();
            await resized.SaveAsPngAsync(ms, cancellationToken).ConfigureAwait(false);
            pngEntries.Add((size, ms.ToArray()));
        }

        using var ico = new MemoryStream();
        using var writer = new BinaryWriter(ico);

        // ICONDIR header (6 bytes)
        writer.Write((ushort)0); // Reserved
        writer.Write((ushort)1); // Type: 1 = ICO
        writer.Write((ushort)pngEntries.Count);

        var offset = 6 + (16 * pngEntries.Count);
        foreach (var (size, bytes) in pngEntries)
        {
            var dimByte = size >= 256 ? (byte)0 : (byte)size;
            writer.Write(dimByte);           // Width
            writer.Write(dimByte);           // Height
            writer.Write((byte)0);           // ColorCount
            writer.Write((byte)0);           // Reserved
            writer.Write((ushort)1);         // Planes
            writer.Write((ushort)32);        // BitCount
            writer.Write((uint)bytes.Length);// BytesInRes
            writer.Write((uint)offset);      // ImageOffset
            offset += bytes.Length;
        }

        foreach (var (_, bytes) in pngEntries)
        {
            writer.Write(bytes);
        }

        writer.Flush();
        return ico.ToArray();
    }
}
