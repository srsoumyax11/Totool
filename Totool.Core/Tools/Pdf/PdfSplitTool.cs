using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Pdf;

public sealed class PdfSplitTool : ITool, IToolPreview
{
    public const string ToolId = "pdf.split";

    public string Id => ToolId;
    public string Category => "PDF";
    public string Name => "Extract Pages";
    public string Description => "Extract specific pages, odd pages, or even pages into a new PDF.";
    public bool HasVisualPreview => false;

    public IReadOnlyList<string> SupportedExtensions { get; } = [".pdf"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "mode",
            Label = "Selection Mode",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "Custom Range",
            Choices = ["Custom Range", "Odd Pages Only", "Even Pages Only"],
        },
        new()
        {
            Id = "pages",
            Label = "Page Range (e.g. 1-3, 5)",
            Kind = ToolOptionKind.Text,
            DefaultValue = "1",
            VisibleWhen = opts => ToolOptionHelper.GetString(opts, "mode", "Custom Range") == "Custom Range",
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_extracted.pdf"));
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

        using var input = PdfToolHelpers.OpenDocument(inputPath, PdfDocumentOpenMode.Import);
        var indices = ResolvePageIndices(options, input.PageCount);
        if (indices.Count == 0)
        {
            return ToolExecutionResult.Fail($"No valid pages matched (PDF has {input.PageCount} pages).");
        }

        using var output = new PdfDocument();
        foreach (var pageIndex in indices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.AddPage(input.Pages[pageIndex]);
        }

        progress?.Report(0.7);
        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPath,
            stream =>
            {
                output.Save(stream, closeStream: false);
                return Task.CompletedTask;
            },
            cancellationToken).ConfigureAwait(false);

        progress?.Report(1.0);
        return ToolExecutionResult.Ok(outputPath, originalBytes, outputBytes);
    }

    public Task<ToolPreviewResult?> GeneratePreviewAsync(
        string inputPath,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return Task.FromResult<ToolPreviewResult?>(null);
        }

        using var input = PdfToolHelpers.OpenDocument(inputPath, PdfDocumentOpenMode.Import);
        var indices = ResolvePageIndices(options, input.PageCount);
        var summary = indices.Count == 0
            ? $"0 of {input.PageCount} pages matched"
            : $"Extracting {indices.Count} of {input.PageCount} page(s)";

        return Task.FromResult<ToolPreviewResult?>(new ToolPreviewResult { SummaryText = summary });
    }

    private static List<int> ResolvePageIndices(IReadOnlyDictionary<string, object?> options, int pageCount)
    {
        var mode = ToolOptionHelper.GetString(options, "mode", "Custom Range");
        if (mode == "Odd Pages Only")
        {
            return Enumerable.Range(0, pageCount).Where(i => (i + 1) % 2 == 1).ToList();
        }
        if (mode == "Even Pages Only")
        {
            return Enumerable.Range(0, pageCount).Where(i => (i + 1) % 2 == 0).ToList();
        }

        var spec = ToolOptionHelper.GetString(options, "pages", "1");
        return ParsePageSpec(spec, pageCount);
    }

    private static List<int> ParsePageSpec(string spec, int pageCount)
    {
        var result = new List<int>();
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.Contains('-', StringComparison.Ordinal))
            {
                var bounds = part.Split('-', 2, StringSplitOptions.TrimEntries);
                if (int.TryParse(bounds[0], out var start) && int.TryParse(bounds[1], out var end))
                {
                    var lo = Math.Clamp(Math.Min(start, end), 1, pageCount);
                    var hi = Math.Clamp(Math.Max(start, end), 1, pageCount);
                    for (var p = lo; p <= hi; p++)
                    {
                        result.Add(p - 1);
                    }
                }
            }
            else if (int.TryParse(part, out var single) && single >= 1 && single <= pageCount)
            {
                result.Add(single - 1);
            }
        }

        return result.Distinct().ToList();
    }
}
