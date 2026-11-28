using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Totool.Core.Abstractions;

public sealed record ToolPreviewResult
{
    public string? SummaryText { get; init; }
    public byte[]? PreviewImageBytes { get; init; }
}

/// <summary>
/// Optional capability interface for tools that can provide a fast, non-destructive live preview
/// (estimated output size, dimensions, or visual thumbnail) as settings change.
/// </summary>
public interface IToolPreview
{
    bool HasVisualPreview => true;

    Task<ToolPreviewResult?> GeneratePreviewAsync(
        string inputPath,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default);

    Task<ToolPreviewResult?> GenerateBatchPreviewAsync(
        IReadOnlyList<string> inputPaths,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default) =>
        inputPaths.Count > 0
            ? GeneratePreviewAsync(inputPaths[0], options, cancellationToken)
            : Task.FromResult<ToolPreviewResult?>(null);
}
