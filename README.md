<div align="center">

<img src="Totool/Assets/Square150x150Logo.scale-200.png" alt="Totool Logo" width="110" />

# Totool

**Fast, 100% offline Windows 10 & 11 File Explorer right-click utilities.**  
Compress, resize, convert, merge, split, protect PDFs & images, inspect metadata, and verify checksums — straight from your right-click menu.

[![Microsoft Store](https://img.shields.io/badge/Microsoft%20Store-Install-0078D4?style=for-the-badge&logo=microsoft&logoColor=white)](https://apps.microsoft.com/detail/9NQFX15ZVC05?hl=en-us&gl=IN&ocid=pdpshare)
[![Release](https://img.shields.io/github/v/release/srsoumyax11/Totool?style=for-the-badge&color=16a34a)](https://github.com/srsoumyax11/Totool/releases)
[![Platform](https://img.shields.io/badge/Windows%2010%20%26%2011-x64-0078D4?style=for-the-badge&logo=windows11&logoColor=white)](https://apps.microsoft.com/detail/9NQFX15ZVC05?hl=en-us&gl=IN&ocid=pdpshare)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg?style=for-the-badge)](LICENSE)

[Get it on Microsoft Store](https://apps.microsoft.com/detail/9NQFX15ZVC05?hl=en-us&gl=IN&ocid=pdpshare) • [GitHub Releases](https://github.com/srsoumyax11/Totool/releases) • [Changelog](CHANGELOG.md) • [Report a Bug](https://github.com/srsoumyax11/Totool/issues/new?template=bug_report.yml) • [Suggest a Feature](https://github.com/srsoumyax11/Totool/issues/new?template=feature_request.yml)

</div>

<div align="center">
  <img src="docs/demo.gif" alt="Totool Demo" width="760" />
</div>

---

## The Problem & Why I Built Totool

Whenever you need to quickly compress a PDF, merge two documents, resize a photo, or strip GPS metadata, the usual reflex is to search Google and open a site like iLovePDF or a random online converter.

That creates two problems:
1. **Privacy Risk:** Most converter websites upload your personal documents, IDs, invoices, and photos to their remote servers.
2. **Unnecessary Friction (even with "local" web apps):** Even if you find a website that processes files locally in your browser, you *still* have to open a browser, navigate to the site, drag-and-drop your file, wait, and re-download a copy back into your Downloads folder.

**I asked myself:** *If the file is already on my PC and can be processed locally, why am I opening a browser at all? Why can't I just right-click the file and convert, compress, or merge it right there?*

That's why I built **Totool**:
- **Zero Uploads, 100% Offline:** Everything runs natively on your PC using Windows Imaging (`Windows.Graphics.Imaging`), `Windows.Data.Pdf`, `Windows.Media.Ocr`, `PDFsharp`, and `Svg`.
- **Right Where You Work:** Right-click any file (or multi-select a batch) in File Explorer → **Totool** → done in seconds.
- **No Menu Clutter:** Lives neatly inside a single **Totool** submenu, and you can toggle individual tools on or off from the **Application Hub** (Start Menu app).
- **Self-Contained:** Ships as a single `.NET 10` MSIX package with an out-of-process COM host (`Totool.exe --com-server`) — no extra runtimes or dependencies required.

---

## Included Tools (20 Utilities)

### Image (Everyday + Dev/VFX/RAW: `PNG`, `JPEG`, `WebP`, `AVIF`, `JXL`, `APNG`, `QOI`, `HEIC/HEIF`, `ICO`, `SVG`, `BMP`, `TIFF`, `GIF`, `TGA`, `DDS`, `EXR`, `HDR`, `JP2`, `PSD/PSB`, `DNG/CR2/CR3/NEF/ARW/RAF/ORF/RW2/PEF`, `PPM/PGM/PBM`, `PCX`, `FITS`, `SGI`, `XBM/XPM`)
> Full per-format capability matrix (Read/Write vs. Decode-Only protections and caveats): **[Supported Image Formats & Capabilities](docs/IMAGE_FORMATS.md)**

> Review of UI accessibility, security, performance, and memory behavior: **[Application Audit](docs/APPLICATION_AUDIT.md)**

- **Compress** — Quality presets, custom slider, **Target KB/MB size**, and a **Never-Grow Guard** so compressed files are never larger than the original.
- **Resize** — Presets (`1080p`, `720p`, `50%`, `25%`), custom scale % (`10%–200%`), or custom width/height with live aspect-ratio lock.
- **Convert Format** — Convert between `PNG`, `JPEG`, `WebP`, `AVIF`, `JXL`, `BMP`, `TIFF`, `GIF`, `TGA`, and `ICO` (with optional resolution scaling & SVG render size).
- **Rotate / Flip** — Rotate left/right or flip horizontally/vertically with live preview.
- **Convert to PDF** — Turn one or multiple images (drag-and-drop reorder) into a PDF.
- **Convert to ICO** — Create multi-resolution Windows `.ico` files (`16`, `32`, `48`, `256`).
- **Strip Metadata** — Inspect and selectively remove EXIF, GPS location, and camera info.

### PDF (`.pdf`)
- **Compress** — Re-compress streams and embedded images by preset, quality, or **Target KB/MB size** (with optional grayscale).
- **Merge PDFs** — Combine multiple PDFs (or mixed PDFs + images) with drag-and-drop reordering, thumbnails, and customizable image page size & margins.
- **Extract Pages** — Extract specific ranges (`1-3, 5`), odd pages, or even pages.
- **Split All Pages** — Export every page into 1-page PDFs or `PNG`/`JPEG` images inside an auto-named folder.
- **Rotate Pages** & **Reverse Pages** — Rotate all pages or reverse page order in one click.
- **Protect with Password** & **Remove Password** — Encrypt PDFs or unlock password-protected PDFs.
- **Strip Metadata** — Inspect and clear Author, Title, Subject, Keywords, Creator, Producer, and XMP.

### Archive, Text & File
- **Extract ZIP** (`.zip`) — Extract archives cleanly with Zip-Slip path-traversal protection.
- **Format / Minify JSON** (`.json`) — Validate and pretty-print or minify JSON files.
- **Extract Text (OCR)** (Images & `.pdf`) — Extract text offline via Windows OCR into `.txt` or a **Searchable PDF**.
- **Checksum / Hash** (`*` All files) — Streaming `SHA-256`, `SHA-512`, `SHA-1`, `MD5`, and `CRC32` with one-click Copy, paste-to-verify, and `.txt` report export.

---

## Installation

### Option 1: Microsoft Store (Recommended)
1. Install **[Totool from the Microsoft Store](https://apps.microsoft.com/detail/9NQFX15ZVC05?hl=en-us&gl=IN&ocid=pdpshare)** *(signed & auto-updates)*.
2. Right-click any supported file in File Explorer → **Totool**.

### Option 2: GitHub Releases (MSIX)
1. Download the latest `.msix` from the [Releases](https://github.com/srsoumyax11/Totool/releases) page.
2. Double-click the `.msix` and click **Install**.

### Option 3: Build from Source
Prerequisites: **.NET 10 SDK** and **Windows 11 SDK (`10.0.26100.0`)** on Windows.

```powershell
git clone https://github.com/srsoumyax11/Totool.git
cd Totool

dotnet build Totool.sln -c Release -p:Platform=x64

# Register locally for testing
$manifest = "Totool\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\AppxManifest.xml"
Add-AppxPackage -Register $manifest
```

---

## Application Hub (Start Menu App)

Launch **Totool** from the Start Menu to open the Management Hub (`ManagementWindow`):

- **Context Menu Tools** — Enable or disable individual utilities or entire categories, reset to defaults, and apply changes immediately on your next right-click.
- **Errors & Logs** — Inspect local failures stored in an offline SQLite database (`%LocalAppData%\Totool\diagnostics.db`, auto-pruned), with **Refresh**, **Export**, **Clear**, and **Report Bug** actions.
- **Notes & Compatibility** — Quick reference for supported formats (`11/11` everyday image groups, PDF, ZIP, JSON, OCR, Checksums) and Windows 10/11 integration details.
- **About & Support** — Current version, manual **Check for Updates** (GitHub Releases API), Microsoft Store rating/share links, and bug reporting.

---

## Frequently Asked Questions (FAQ)

<details>
<summary><strong>Why use Totool instead of iLovePDF or a browser-based local converter?</strong></summary>

Server-based websites upload your private files to third-party servers. Even browser-based local tools force you to open a browser tab, upload/drop files, and download results back to your Downloads folder. Totool runs natively in Windows File Explorer — just right-click the file where it already sits.
</details>

<details>
<summary><strong>Does Totool ever upload my files or collect telemetry?</strong></summary>

Never. All image, PDF, archive, JSON, and hash operations run 100% offline on your PC. Zero analytics, zero ads, zero telemetry. (The only optional network request is if you manually click <em>Check for Updates</em> in the Management Panel, which queries GitHub's public Releases API.)
</details>

<details>
<summary><strong>Does it work on Windows 10 as well as Windows 11?</strong></summary>

Yes! Windows 11 (`22H2 / 24H2`, `x64`) gets the native modern right-click submenu, and Windows 10 (`19041+`) is supported via the classic right-click menu.
</details>

<details>
<summary><strong>Will it clutter my right-click menu?</strong></summary>

No. All tools sit inside a single <strong>Totool</strong> submenu, and only tools matching your selected file type appear. You can also launch <strong>Totool</strong> from the Start Menu to hide any tool or category you don't use.
</details>

<details>
<summary><strong>Are password-protected PDFs supported?</strong></summary>

Standard and 128-bit encrypted PDFs are supported by <strong>Protect with Password</strong> and <strong>Remove Password</strong>. AES-256 encrypted PDFs cannot currently be unlocked.
</details>

---

## Contributing & Feedback

Contributions are welcome! Whether it's a bug fix, UI polish, or a brand-new right-click utility, **adding a new `ITool` takes just one C# class** — the Fluent WPF dialog and File Explorer submenu are generated automatically.

- **Read the [Contributing Guide](CONTRIBUTING.md)** for project layout, a step-by-step code example, local build/test commands, and starter tool ideas.
- **Found a bug?** [Open a Bug Report](https://github.com/srsoumyax11/Totool/issues/new?template=bug_report.yml)
- **Want a new tool or feature?** [Suggest a Feature](https://github.com/srsoumyax11/Totool/issues/new?template=feature_request.yml)

---

## Support & License

Totool is open-source under the [MIT License](LICENSE) and free to use forever — no ads, no nag screens, and no locked features.  
If Totool saves you time, you can support development via [GitHub Sponsors](https://github.com/sponsors/srsoumyax11).

## Code Signing Policy

Free code signing provided by [SignPath.io](https://signpath.io/), using a certificate by [SignPath Foundation](https://signpath.org/).
- **Approvers:** [@srsoumyax11](https://github.com/srsoumyax11)

## Privacy Policy

Totool processes all files 100% locally on your Windows device. It does not collect, transmit, or share any files, metadata, personal information, or usage telemetry. Error diagnostics shown in the **Errors & Logs** tab are stored strictly locally in `%LocalAppData%\Totool\diagnostics.db` (SQLite) and can be cleared at any time. Only the optional **Check for Updates** button in the Application Hub contacts the public GitHub Releases API (`api.github.com`) to check the latest version tag.
