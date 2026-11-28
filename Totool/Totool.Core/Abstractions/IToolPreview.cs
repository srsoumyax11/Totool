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
}
