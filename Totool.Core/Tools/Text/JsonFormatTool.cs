using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Text;

public sealed class JsonFormatTool : ITool, IToolPreview
{
    public const string ToolId = "text.json";

    public string Id => ToolId;
    public string Category => "Text";
    public string Name => "Format / Minify JSON";
    public string Description => "Pretty-print or minify a JSON file with validation.";
    public bool HasVisualPreview => false;

    public IReadOnlyList<string> SupportedExtensions { get; } = [".json"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "mode",
            Label = "Formatting Mode",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "Pretty Print (Indented)",
            Choices = ["Pretty Print (Indented)", "Minify (Compact)"],
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var mode = ToolOptionHelper.GetString(options, "mode", "Pretty Print (Indented)");
        var suffix = mode.StartsWith("Minify", StringComparison.OrdinalIgnoreCase) ? "_min" : "_formatted";
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}{suffix}.json"));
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

        var mode = ToolOptionHelper.GetString(options, "mode", "Pretty Print (Indented)");
        var indented = !mode.StartsWith("Minify", StringComparison.OrdinalIgnoreCase);

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.2);

        using var inputStream = File.OpenRead(inputPath);
        using var doc = await JsonDocument.ParseAsync(inputStream, cancellationToken: cancellationToken).ConfigureAwait(false);
        progress?.Report(0.6);

        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPath,
            async stream =>
            {
                await using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented });
                doc.WriteTo(writer);
                await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            },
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

        var mode = ToolOptionHelper.GetString(options, "mode", "Pretty Print (Indented)");
        var indented = !mode.StartsWith("Minify", StringComparison.OrdinalIgnoreCase);
        var originalBytes = new FileInfo(inputPath).Length;

        try
        {
            using var inputStream = File.OpenRead(inputPath);
            using var doc = await JsonDocument.ParseAsync(inputStream, cancellationToken: cancellationToken).ConfigureAwait(false);
            using var ms = new MemoryStream();
            await using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = indented }))
            {
                doc.WriteTo(writer);
                await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            return new ToolPreviewResult
            {
                SummaryText = $"Valid JSON  •  {originalBytes:N0} B → {ms.Length:N0} B",
            };
        }
        catch (JsonException ex)
        {
            return new ToolPreviewResult
            {
                SummaryText = $"Invalid JSON (line {ex.LineNumber}): {ex.Message}",
            };
        }
    }
}
