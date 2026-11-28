using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Security;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Pdf;

public sealed class PdfUnlockTool : IBatchTool
{
    public const string ToolId = "pdf.unlock";

    public string Id => ToolId;
    public string Category => "PDF";
    public string Name => "Remove Password";
    public string Description => "Unlock a password-protected PDF and save an unencrypted copy.";

    public IReadOnlyList<string> SupportedExtensions { get; } = [".pdf"];
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "password",
            Label = "Current Password",
            Kind = ToolOptionKind.Password,
            DefaultValue = string.Empty,
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_unlocked.pdf"));
    }

    public string GetDefaultBatchOutputPath(IReadOnlyList<string> inputPaths, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPaths[0]) ?? string.Empty;
        return OutputPathHelper.GetUniqueDirectoryPath(Path.Combine(dir, "Unlocked_PDFs"));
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

        var password = ToolOptionHelper.GetString(options, "password", string.Empty);
        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.2);

        try
        {
            using var input = string.IsNullOrEmpty(password)
                ? PdfReader.Open(inputPath, PdfDocumentOpenMode.Import)
                : PdfReader.Open(inputPath, password, PdfDocumentOpenMode.Import);

            using var output = new PdfSharp.Pdf.PdfDocument();
            for (var i = 0; i < input.PageCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                output.AddPage(input.Pages[i]);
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
        catch (PdfReaderException ex)
        {
            return ToolExecutionResult.Fail($"Incorrect password or unsupported PDF encryption ({ex.Message}).");
        }
        catch (Exception ex)
        {
            return ToolExecutionResult.Fail($"Could not unlock PDF: {ex.Message}");
        }
    }

    public Task<ToolExecutionResult> ExecuteBatchAsync(
        IReadOnlyList<string> inputPaths,
        string outputPathOrFolder,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default) =>
        BatchToolHelper.RunPerFileBatchAsync(this, inputPaths, outputPathOrFolder, options, progress, cancellationToken);
}
