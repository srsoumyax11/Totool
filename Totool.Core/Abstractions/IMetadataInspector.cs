using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Totool.Core.Abstractions;

public sealed record MetadataItem
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required string ValuePreview { get; init; }
    public bool RemoveByDefault { get; init; } = true;
}

/// <summary>
/// Optional capability for metadata-cleaning tools to list detected metadata fields
/// so the user can choose which items to remove (strikethrough) or keep.
/// </summary>
public interface IMetadataInspector : ITool
{
    Task<IReadOnlyList<MetadataItem>> InspectMetadataAsync(
        string inputPath,
        CancellationToken cancellationToken = default);
}
