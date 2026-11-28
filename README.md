<div align="center">

<img src="Totool/Assets/Square150x150Logo.scale-200.png" alt="Totool Logo" width="110" />

# Totool

**Fast, 100% offline Windows 11 File Explorer right-click utilities.**  
Compress, resize, convert, merge, split, protect, inspect metadata, and verify checksums — straight from your right-click menu.

[![Release](https://img.shields.io/github/v/release/srsoumyax11/Totool?style=for-the-badge&color=16a34a)](https://github.com/srsoumyax11/Totool/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg?style=for-the-badge)](LICENSE)
[![Platform](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=for-the-badge&logo=windows11&logoColor=white)](https://github.com/srsoumyax11/Totool/releases)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)

[Download Latest MSIX](https://github.com/srsoumyax11/Totool/releases) • [Report a Bug](https://github.com/srsoumyax11/Totool/issues/new?template=bug_report.yml) • [Suggest a Feature](https://github.com/srsoumyax11/Totool/issues/new?template=feature_request.yml)

</div>

---

## Why Totool?

- **Native Windows 11 Menu:** Lives cleanly inside the modern File Explorer right-click menu (no extra clutter).
- **100% Local & Private:** Uses built-in Windows Imaging (`Windows.Graphics.Imaging`), `Windows.Data.Pdf`, and `PDFsharp`. Zero cloud uploads, zero telemetry.
- **Self-Contained:** Ships as a single self-contained `.NET 10` MSIX package — no separate runtime download required.
- **Customizable:** Launch **Totool** from the Start Menu to toggle any tool or category on/off in your right-click menu.

---

## Included Tools (19 Utilities)

| Category | Tools | Supported Formats |
| :--- | :--- | :--- |
| **Image** | **Compress** *(Quality presets + Target KB/MB size + Never-Grow guard)*, **Resize** *(Presets, Scale %, Custom px with live aspect-ratio lock)*, **Convert Format**, **Rotate / Flip**, **Convert to PDF** *(drag-and-drop reorder)*, **Convert to ICO**, **Strip Metadata** *(EXIF/GPS inspector)* | `.png`, `.jpg`, `.jpeg`, `.webp` *(read)*, `.bmp`, `.tiff`, `.gif` |
| **PDF** | **Compress**, **Merge PDFs** *(drag-and-drop reorder with thumbnails)*, **Extract Pages**, **Split All Pages** *(1-page PDFs or PNG/JPEG into auto-named folder)*, **Rotate Pages**, **Reverse Pages**, **Protect with Password**, **Remove Password**, **Strip Metadata** | `.pdf` |
| **Archive** | **Extract ZIP** | `.zip` |
| **Text** | **Format / Minify JSON** | `.json` |
| **File** | **Checksum / Hash** *(Streaming `SHA-256`, `SHA-512`, `SHA-1`, `MD5`, `CRC32` + one-click Copy & hash verification)* | `*` *(All files)* |

---

## Requirements

- **OS:** Windows 11 (22H2 / 24H2, `x64`) for the native modern context menu *(also works on Windows 10 `19041+` via "Show more options")*.
- **Dependencies:** None (self-contained `.NET 10` runtime included).

---

## Installation

### Option 1: From GitHub Releases (MSIX)
1. Download the latest `.msix` from the [Releases](https://github.com/srsoumyax11/Totool/releases) page.
2. Double-click the `.msix` and click **Install**.
3. Right-click any supported file in File Explorer → **Totool**.

### Option 2: Build from Source
Prerequisites: **.NET 10 SDK** and **Windows 11 SDK (`10.0.26100.0`)** on Windows.

```powershell
git clone https://github.com/srsoumyax11/Totool.git
cd Totool

dotnet build Totool.ShellExtension\Totool.ShellExtension.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64
dotnet build Totool\Totool.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64

# Register locally for testing
$manifest = "Totool\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\AppxManifest.xml"
Add-AppxPackage -Register $manifest -ForceApplicationShutdown -ForceUpdateFromAnyVersion
```

---

## Contributing & Feedback

- **Found a bug?** [Open a Bug Report](https://github.com/srsoumyax11/Totool/issues/new?template=bug_report.yml)
- **Want a new tool or feature?** [Suggest a Feature](https://github.com/srsoumyax11/Totool/issues/new?template=feature_request.yml)
- **Want to contribute code?** Check out [CONTRIBUTING.md](CONTRIBUTING.md) — adding a new `ITool` automatically generates its Fluent WPF UI.

---

## Support & License

Totool is open-source under the [MIT License](LICENSE) and free to use forever — no ads, no nag screens, and no locked features.  
If Totool saves you time, you can support development via [GitHub Sponsors](https://github.com/sponsors/srsoumyax11).

## Code Signing Policy

Free code signing provided by [SignPath.io](https://signpath.io/), using a certificate by [SignPath Foundation](https://signpath.org/).
- **Approvers:** [@srsoumyax11](https://github.com/srsoumyax11)

## Privacy Policy

Totool processes all files 100% locally on your Windows device. It does not collect, store, transmit, or share any files, metadata, personal information, or usage telemetry. Only the optional **Check for Updates** button in the Management Panel contacts the public GitHub Releases API (`api.github.com`) to check the latest version tag.
