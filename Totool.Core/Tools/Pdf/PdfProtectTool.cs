using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Security;
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Pdf;

public sealed class PdfProtectTool : IBatchTool
{
    public const string ToolId = "pdf.protect";

    public string Id => ToolId;
    public string Category => "PDF";
    public string Name => "Protect with Password";
    public string Description => "Encrypt a PDF with an open password and optional editing restrictions.";

    public IReadOnlyList<string> SupportedExtensions { get; } = [".pdf"];
    public bool CombinesToSingleFile => false;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "userPassword",
            Label = "Open Password",
            Kind = ToolOptionKind.Password,
            DefaultValue = string.Empty,
        },
        new()
        {
            Id = "restrictPermissions",
            Label = "Restrict printing or copying",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = false,
        },
        new()
        {
            Id = "ownerPassword",
            Label = "Permissions Password (optional)",
            Kind = ToolOptionKind.Password,
            DefaultValue = string.Empty,
            VisibleWhen = opts => ToolOptionHelper.GetBool(opts, "restrictPermissions", false),
        },
        new()
        {
            Id = "allowPrint",
            Label = "Allow printing",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = true,
            GroupKey = "perms",
            VisibleWhen = opts => ToolOptionHelper.GetBool(opts, "restrictPermissions", false),
        },
        new()
        {
            Id = "allowCopy",
            Label = "Allow copying text",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = false,
            GroupKey = "perms",
            VisibleWhen = opts => ToolOptionHelper.GetBool(opts, "restrictPermissions", false),
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_protected.pdf"));
    }

    public string GetDefaultBatchOutputPath(IReadOnlyList<string> inputPaths, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPaths[0]) ?? string.Empty;
        return OutputPathHelper.GetUniqueDirectoryPath(Path.Combine(dir, "Protected_PDFs"));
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

        var userPassword = ToolOptionHelper.GetString(options, "userPassword", string.Empty);
        var restrictPermissions = ToolOptionHelper.GetBool(options, "restrictPermissions", false);
        var ownerPassword = ToolOptionHelper.GetString(options, "ownerPassword", string.Empty);

        if (string.IsNullOrEmpty(userPassword) && (!restrictPermissions || string.IsNullOrEmpty(ownerPassword)))
        {
            return ToolExecutionResult.Fail("Please enter an Open Password (or a Permissions Password).");
        }

        var originalBytes = new FileInfo(inputPath).Length;
        progress?.Report(0.2);

        try
        {
            using var document = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);
            var security = document.SecuritySettings;

            if (!string.IsNullOrEmpty(userPassword))
            {
                security.UserPassword = userPassword;
            }

            security.OwnerPassword = !string.IsNullOrEmpty(ownerPassword)
                ? ownerPassword
                : userPassword;

            if (restrictPermissions)
            {
                var allowPrint = ToolOptionHelper.GetBool(options, "allowPrint", true);
                var allowCopy = ToolOptionHelper.GetBool(options, "allowCopy", false);
                security.PermitPrint = allowPrint;
                security.PermitFullQualityPrint = allowPrint;
                security.PermitExtractContent = allowCopy;
                security.PermitModifyDocument = false;
                security.PermitAnnotations = false;
                security.PermitFormsFill = false;
                security.PermitAssembleDocument = false;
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
        catch (Exception ex)
        {
            return ToolExecutionResult.Fail($"Could not protect PDF: {ex.Message}");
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
