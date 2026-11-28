# Totool

**Fast, offline Windows 11 File Explorer right-click utilities.**  
Right-click any image, PDF, ZIP, JSON, or general file in File Explorer to compress, convert, merge, split, protect, inspect metadata, or verify checksums — with zero cloud uploads and zero clutter.

---

## Features

### Image (`JPG`, `PNG`, `WebP`, `BMP`, `GIF`, `TIFF`, `ICO`)
- **Compress** — Quality presets + live file-size estimate and before/after preview.
- **Resize** — Scale by percentage or target dimensions.
- **Convert Format** — Convert between `JPG`, `PNG`, `WebP`, `BMP`, `GIF`, and `TIFF`.
- **Rotate / Flip** — Lossless orientation transforms.
- **Image to PDF** — Combine one or multiple images (drag-and-drop reorder) into a single PDF.
- **Image to ICO** — Generate multi-size Windows `.ico` files.
- **Strip Metadata** — Inspect and selectively remove EXIF/XMP/IPTC tags.

### PDF (`.pdf`)
- **Compress** — Reduce PDF file size locally.
- **Merge PDFs** — Drag-and-drop reorder with page count & thumbnail previews.
- **Extract Pages** — Extract custom page ranges, odd pages, or even pages.
- **Split All Pages** — Export every page as individual 1-page PDFs or `PNG` / `JPEG` images into an auto-named folder.
- **Rotate Pages** / **Reverse Pages** — Reorient or reverse page order.
- **Protect with Password** — Encrypt PDFs with an open password and optional print/copy restrictions.
- **Remove Password** — Unlock password-protected PDFs.
- **Strip Metadata** — Remove document info/author/producer metadata.

### Archive, Text & File
- **Archive › Extract ZIP** — Extract `.zip` archives cleanly into a folder.
- **Text › Format / Minify JSON** — Pretty-print or minify `.json` files.
- **File › Checksum / Hash** *(All files `*`)* — Streaming `SHA-256`, `SHA-512`, `SHA-1`, `MD5`, and `CRC32` with one-click Copy, hash verification, and report export.

### Management Panel
Launch **Totool** from the Start Menu to open the Management Panel:
- Toggle individual tools or entire categories on/off in the right-click menu.
- View compatibility notes or restart File Explorer in one click.
- Report bugs or suggest new tools directly on GitHub.

---

## Requirements

- **OS:** Windows 11 (22H2 / 24H2, x64) for the native modern right-click menu *(also works on Windows 10 19041+ via "Show more options")*.
- **Runtime:** Self-contained `.NET 10` (no separate runtime install required).

---

## Installation

### Option 1: From Releases (MSIX)
1. Download the latest `.msix` package from the [Releases](https://github.com/srsoumyax11/Totool/releases) page.
2. Double-click the `.msix` file and click **Install**.
3. Right-click any supported file in File Explorer → **Totool**.

### Option 2: Build from Source
Prerequisites: **.NET 10 SDK** and **Windows 11 SDK (10.0.26100.0)** on Windows.

```powershell
git clone https://github.com/srsoumyax11/Totool.git
cd Totool

dotnet build Totool.ShellExtension\Totool.ShellExtension.csproj -c Release -p:Platform=x64
dotnet build Totool\Totool.csproj -c Release -p:Platform=x64

# Register locally for testing
$manifest = "Totool\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\AppxManifest.xml"
Add-AppxPackage -Register $manifest -ForceApplicationShutdown -ForceUpdateFromAnyVersion
```

---

## Feedback, Bugs & Contributions

- **Found a bug?** [Open a Bug Report](https://github.com/srsoumyax11/Totool/issues/new?template=bug_report.yml)
- **Have an idea or want a new tool?** [Suggest a Feature](https://github.com/srsoumyax11/Totool/issues/new?template=feature_request.yml)
- **Want to contribute?** Read [CONTRIBUTING.md](CONTRIBUTING.md) to get started.

---

## Support & License

Totool is open-source under the [MIT License](LICENSE) and free to use forever — no ads, no nag screens, and no locked features.  
If Totool saves you time, you can support development via [GitHub Sponsors](https://github.com/sponsors/srsoumyax11).

## Code Signing Policy

Free code signing provided by [SignPath.io](https://signpath.io/), using a certificate by [SignPath Foundation](https://signpath.org/).
- **Approvers:** [@srsoumyax11](https://github.com/srsoumyax11)
