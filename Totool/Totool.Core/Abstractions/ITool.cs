using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Totool.Core.Abstractions;

/// <summary>
/// Contract for any file-processing tool in Totool (e.g., image.compress, pdf.compress).
/// Implementing this interface and registering it in <see cref="ToolRegistry"/> automatically
/// exposes the tool to both the UI dialog and context-menu routing.
/// </summary>
public interface ITool
{
    /// <summary>Unique stable identifier, e.g. "image.compress".</summary>
    string Id { get; }

    /// <summary>Top-level menu category, e.g. "Image" or "PDF".</summary>
    string Category { get; }

    /// <summary>Action display name inside the category submenu, e.g. "Compress".</summary>
    string Name { get; }

    /// <summary>Short description shown in the settings dialog.</summary>
    string Description { get; }

    /// <summary>Lowercase file extensions with leading dot, e.g. ".png", ".jpg".</summary>
    IReadOnlyList<string> SupportedExtensions { get; }

    /// <summary>Declarative options rendered dynamically by the settings window.</summary>
    IReadOnlyList<ToolOptionDescriptor> Options { get; }

    /// <summary>Computes the default output file path for a given input file and option set.</summary>
    string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options);

    /// <summary>Executes the tool on <paramref name="inputPath"/> and writes the result to <paramref name="outputPath"/>.</summary>
    Task<ToolExecutionResult> ExecuteAsync(
        string inputPath,
        string outputPath,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
