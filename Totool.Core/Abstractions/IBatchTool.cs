using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Totool.Core.Abstractions;

/// <summary>
/// Optional capability interface for tools that support processing multiple selected files at once.
/// </summary>
public interface IBatchTool : ITool
{
    /// <summary>
    /// True if multiple inputs are combined into a single output file (e.g. multiple images -> one PDF).
    /// False if each input produces its own output file inside a target folder (e.g. batch compress/resize).
    /// </summary>
    bool CombinesToSingleFile { get; }

    /// <summary>
    /// True if this tool only makes sense when 2 or more files are selected (e.g. Merge PDFs).
    /// </summary>
    bool RequiresMultipleFiles => false;

    /// <summary>
    /// Optional selection-level filter when a tool supports mixed file types (e.g. PDFs + images).
    /// </summary>
    bool SupportsSelection(IReadOnlyList<string> inputPaths) => true;

    string GetDefaultBatchOutputPath(IReadOnlyList<string> inputPaths, IReadOnlyDictionary<string, object?> options);

    Task<ToolExecutionResult> ExecuteBatchAsync(
        IReadOnlyList<string> inputPaths,
        string outputPathOrFolder,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
