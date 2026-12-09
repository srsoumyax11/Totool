# Contributing to Totool

Thanks for your interest in contributing to **Totool**! Whether you want to fix a bug, improve the UI, write tests, or add a brand-new right-click utility, Totool is built so you can add a full tool in a single C# file without writing any XAML or Explorer shell boilerplate.

---

## Project Structure

- **`Totool.Core/`** — Platform-agnostic tool implementations (`ITool`, `IBatchTool`, `IToolPreview`, `IMetadataInspector`, `IChecksumInspector`), `ToolRegistry`, `TotoolSettings`, and `Diagnostics/ErrorLogStore` (local SQLite error log).
- **`Totool.ShellExtension/`** — Windows File Explorer `IExplorerCommand` implementation (`TotoolExplorerCommand` & `TotoolSubCommand`), referenced directly by `Totool`.
- **`Totool/`** — Fluent WPF UI (`ToolDialogWindow`, `ManagementWindow`), out-of-process COM server (`ComServerHost.cs` via `Totool.exe --com-server`), MSIX `Package.appxmanifest`, and assets.
- **`Totool.Tests/`** — xUnit test suite covering core tools, diagnostics, helpers, and edge cases.

---

## Adding a New Tool (3 Steps)

### 1. Create your tool class in `Totool.Core/Tools/<Category>/`
Implement `ITool` (or `IBatchTool` to support multi-file selection, and `IToolPreview` for live preview):

```csharp
using Totool.Core.Abstractions;

namespace Totool.Core.Tools.Text;

public sealed class ExampleTool : ITool
{
    public const string ToolId = "text.example";

    public string Id => ToolId;
    public string Category => "Text";
    public string Name => "Example Tool";
    public string Description => "Short description shown in tooltips and settings.";
    public IReadOnlyList<string> SupportedExtensions { get; } = [".txt"];

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } =
    [
        new()
        {
            Id = "uppercase",
            Label = "Convert to UPPERCASE",
            Kind = ToolOptionKind.Toggle,
            DefaultValue = true,
        },
    ];

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, $"{stem}_out.txt"));
    }

    public async Task<ToolExecutionResult> ExecuteAsync(
        string inputPath,
        string outputPath,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var text = await File.ReadAllTextAsync(inputPath, cancellationToken);
        var upper = ToolOptionHelper.GetBool(options, "uppercase", true);
        var result = upper ? text.ToUpperInvariant() : text.ToLowerInvariant();
        var bytes = System.Text.Encoding.UTF8.GetBytes(result);

        var outBytes = await ToolOptionHelper.WriteAtomicAsync(
            outputPath,
            s => s.WriteAsync(bytes, cancellationToken).AsTask(),
            cancellationToken);

        return ToolExecutionResult.Ok(outputPath, new FileInfo(inputPath).Length, outBytes);
    }
}
```

### 2. Register it in `Totool.Core/ToolRegistry.cs`
Add `new ExampleTool()` to `ToolRegistry.Default`. The Fluent WPF dialog and File Explorer submenu pick it up automatically.

### 3. Add a unit test in `Totool.Tests/`
Add tests verifying normal execution and edge cases (missing files, invalid input, etc.).

---

## Guidelines

- **100% Offline & Private:** Never add network calls, analytics, or telemetry.
- **Zero-Bloat Dependencies:** Prefer `.NET 10` and existing dependencies (`Windows.Graphics.Imaging`, `Windows.Data.Pdf`, `Windows.Media.Ocr`, `PDFsharp`, `Svg`, `Magick.NET-Q8-x64`, `Microsoft.Data.Sqlite`). Please open an issue before introducing a new NuGet package.
- **Safe File Writes:** Always write outputs with `ToolOptionHelper.WriteAtomicAsync` so **Overwrite original file** is crash-safe.

---

## Building & Testing Locally

**Prerequisites:** [.NET 10 SDK](https://dotnet.microsoft.com/) and Windows 10/11 SDK (`10.0.26100.0`).

```powershell
# Run automated tests
dotnet test Totool.Tests\Totool.Tests.csproj -c Release -p:Platform=x64

# Build Solution (Release x64)
dotnet build Totool.sln -c Release -p:Platform=x64

# Register locally for testing in File Explorer
$manifest = "Totool\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\AppxManifest.xml"
Add-AppxPackage -Register $manifest
```

---

## Ideas for First Contributions

Looking for something to build? Here are a few great starter tools:
- **Image:** Add watermark or crop to aspect ratio
- **PDF:** Add page numbers, reorder/delete specific pages, or PDF → Text
- **Text / Dev:** Base64 encode/decode, CSV ↔ JSON, or XML formatter
- **Archive:** Create `.zip` from selected files or extract `.tar.gz`

---

## Pull Request Checklist

- Keep changes focused and clean (`0` build warnings, `0` errors).
- Run `dotnet test Totool.Tests\Totool.Tests.csproj -c Release -p:Platform=x64` and confirm all tests pass.
- Update `README.md` if you add a new tool or supported file format.
