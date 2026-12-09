namespace Totool.Core.Abstractions;

public sealed record ToolExecutionResult
{
    public required bool Success { get; init; }
    public string? OutputPath { get; init; }
    public long OriginalBytes { get; init; }
    public long OutputBytes { get; init; }
    public string? ErrorMessage { get; init; }
    public string? Notice { get; init; }

    public double SavedPercent => OriginalBytes > 0
        ? (1.0 - (double)OutputBytes / OriginalBytes) * 100.0
        : 0.0;

    public static ToolExecutionResult Ok(
        string outputPath,
        long originalBytes,
        long outputBytes,
        string? notice = null) => new()
    {
        Success = true,
        OutputPath = outputPath,
        OriginalBytes = originalBytes,
        OutputBytes = outputBytes,
        Notice = notice,
    };

    public static ToolExecutionResult Fail(string message) => new()
    {
        Success = false,
        ErrorMessage = message,
    };
}
