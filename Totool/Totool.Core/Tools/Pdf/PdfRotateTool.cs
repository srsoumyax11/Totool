using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf.IO;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Pdf;

public sealed class PdfRotateTool : ITool
{
    public const string ToolId = "pdf.rotate";

    public string Id => ToolId;
    public string Category => "PDF";
    public string Name => "Rotate Pages";
    public string Description => "Rotate all pages in the PDF by 90° or 180°.";

    public IReadOnlyList<string> SupportedExtensions { get; } = [".pdf"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "angle",
            Label = "Rotation",
            Kind = ToolOptionKind.Dropdown,
            DefaultValue = "90° CW",
            Choices = ["90° CW", "90° CCW", "180°"],
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_rotated.pdf"));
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

        var angleChoice = ToolOptionHelper.GetString(options, "angle", "90° CW");
        var delta = angleChoice switch
        {
            "90° CCW" => 270,
            "180°" => 180,
            _ => 90,
        };

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.15);

        using var document = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
        foreach (var page in document.Pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            page.Rotate = (page.Rotate + delta) % 360;
        }

        progress?.Report(0.7);
        var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPath,
            stream =>
            {
                document.Save(stream, closeStream: false);
                return Task.CompletedTask;
            },
            cancellationToken).ConfigureAwait(false);

        progress?.Report(1.0);
        return ToolExecutionResult.Ok(outputPath, originalBytes, outputBytes);
    }
}
