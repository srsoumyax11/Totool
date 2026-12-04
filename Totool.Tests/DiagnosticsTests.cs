using System.IO;
using Totool.Core.Diagnostics;
using Xunit;

namespace Totool.Tests;

public sealed class DiagnosticsTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"TotoolDiagTests_{Guid.NewGuid():N}");
    private readonly string _dbPath;

    public DiagnosticsTests()
    {
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "diagnostics.db");
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void ErrorLogStore_LogsReadsExportsAndClears()
    {
        Assert.Equal(0, ErrorLogStore.GetCount(_dbPath));
        Assert.Empty(ErrorLogStore.GetRecent(50, _dbPath));

        ErrorLogStore.Log(
            "Tool.Execute",
            "Sample failure",
            toolId: "pdf.compress",
            fileExtension: ".pdf",
            exception: new InvalidOperationException("Boom"),
            dbPath: _dbPath);

        Assert.Equal(1, ErrorLogStore.GetCount(_dbPath));
        var entries = ErrorLogStore.GetRecent(50, _dbPath);
        var entry = Assert.Single(entries);
        Assert.Equal("Tool.Execute", entry.Source);
        Assert.Equal("pdf.compress", entry.ToolId);
        Assert.Equal(".pdf", entry.FileExtension);
        Assert.Equal("Sample failure", entry.Message);
        Assert.Contains("Boom", entry.Details, StringComparison.Ordinal);

        var txt = ErrorLogStore.ExportAsText(entries);
        Assert.Contains("Totool Diagnostics Report", txt, StringComparison.Ordinal);
        Assert.Contains("Sample failure", txt, StringComparison.Ordinal);

        var json = ErrorLogStore.ExportAsJson(entries);
        Assert.Contains("\"Sample failure\"", json, StringComparison.Ordinal);

        ErrorLogStore.Clear(_dbPath);
        Assert.Equal(0, ErrorLogStore.GetCount(_dbPath));
    }
}
