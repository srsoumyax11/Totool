# Contributing to Totool

Contributions are welcome! Whether you want to fix a bug, polish the UI, or add a new right-click utility, Totool is designed to be modular and easy to extend.

## Project Structure

- `Totool.Core/` — Platform-agnostic tool implementations (`ITool`, `IBatchTool`, `IToolPreview`, `IMetadataInspector`, `IChecksumInspector`), `ToolRegistry`, and `TotoolSettings`.
- `Totool.ShellExtension/` — Native Windows 11 `IExplorerCommand` COM surrogate (`Totool.ShellExtension.comhost.dll`).
- `Totool/` — Fluent WPF UI (`ToolDialogWindow`, `ManagementWindow`), MSIX `Package.appxmanifest`, and assets.

## Adding a New Tool

1. Create a class implementing `ITool` (or `IBatchTool` for multi-file support) in `Totool.Core/Tools/<Category>/`.
2. Declare its `Options` using `ToolOptionDescriptor` (`Slider`, `Dropdown`, `Toggle`, `Text`, `Password`, `Segmented`, `Info`, `ActionSequence`). The WPF dialog renders them automatically.
3. Register an instance of your tool in `ToolRegistry.Default` inside `Totool.Core/ToolRegistry.cs`.
4. Avoid heavy third-party dependencies when .NET 10, `ImageSharp`, `PDFsharp`, or Windows WinRT APIs already cover the task.

## Building & Testing Locally

```powershell
# 1. Build Shell Extension & App (x64)
dotnet build Totool.ShellExtension\Totool.ShellExtension.csproj -c Debug -p:Platform=x64
dotnet build Totool\Totool.csproj -c Debug -p:Platform=x64

# 2. Register the MSIX manifest for local testing
$manifest = "Totool\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\AppxManifest.xml"
Add-AppxPackage -Register $manifest -ForceApplicationShutdown -ForceUpdateFromAnyVersion
```

## Pull Request Checklist

- Keep changes focused and modular.
- Verify the solution builds cleanly with `0` errors.
- Test your tool directly from Windows 11 File Explorer right-click menu.
- Update `README.md` if you add a new user-facing tool or supported file format.
