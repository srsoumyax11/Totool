using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Totool.Core.Abstractions;

public sealed record ChecksumEntry
{
    public required string Algorithm { get; init; }
    public required string Value { get; init; }
}

/// <summary>
/// Optional capability for tools that compute and display file checksums/hashes interactively.
/// </summary>
public interface IChecksumInspector : ITool
{
    Task<IReadOnlyList<ChecksumEntry>> ComputeChecksumsAsync(
        string inputPath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
