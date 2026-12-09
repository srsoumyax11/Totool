# Changelog

All notable changes to **Totool** are documented in this file.

## [0.1.10] - 2026-12-10

### Added
- **Native WebP & AVIF Encoding/Decoding (`Totool.Core`):** Added `Magick.NET-Q8-x64` (`15.1.1`) for 100% offline WebP and AVIF reading and writing with alpha transparency preserved (no external Store extensions required).
- **48 Supported Image Extensions (`Totool.Core` & `docs/IMAGE_FORMATS.md`):** Expanded support across `JXL`, `APNG`, `QOI`, `TGA`, `DDS`, `EXR`, `HDR`, `JP2`/`J2K`/`J2C`, `PPM`/`PGM`/`PBM`/`PNM`/`PAM`, `XBM`/`XPM`, `PCX`, `FITS`, `SGI`, `RAS`, `WBMP`, plus decode-only overwrite protection for `.psd`/`.psb` and Camera RAWs (`.dng`, `.cr2`, `.cr3`, `.nef`, `.arw`, `.raf`, `.orf`, `.rw2`, `.pef`).
- **New `Convert Format` Targets (`Totool.Core`):** Added `WEBP`, `AVIF`, `JXL`, and `TGA` to the target format dropdown with Quality slider support (`JPEG`, `WEBP`, `AVIF`, `JXL`).

### Improved
- **Unified Compress Dialog (`Totool` & `Totool.Core`):** Replaced the redundant Mode tabs and Compression Level dropdown with a single color-coded **Red / Amber / Green** Quality slider, direct optional **Target Size** input, full-width live size estimate, and a clear resize-dimension notice in the completion banner when target-size downscaling runs.

## [0.1.9] - 2026-12-09

### Added
- **Errors & Logs Tab (`Totool.Core` & `Totool`):** Added local SQLite error diagnostics (`ErrorLogStore` via `Microsoft.Data.Sqlite`, auto-pruned) and an **Errors & Logs** tab inside the Application Hub (`ManagementWindow`) with Refresh, Export, Clear, and Report Bug actions.

### Fixed & Improved
- **Self-Contained Out-of-Process COM Shell Extension (`Totool` & `Package.appxmanifest`):** Switched Explorer `IExplorerCommand` registration from framework-dependent `comhost.dll` (`SurrogateServer`) to self-contained `<com:ExeServer>` (`Totool.exe --com-server`). Fixes the right-click context menu not appearing on clean Windows 10/11 PCs without `.NET 10` installed globally.
- **Faster Warm & Cold COM Startup (`Totool`):** Extended COM server idle timeout to 2 minutes (`120 s`) and enabled `<PublishReadyToRun>true</PublishReadyToRun>` in Release builds.
- **Security & UI Consistency (`Totool.Core` & `Totool`):** Disabled DTD/external XML resolution in `SvgRasterizer` (`DtdProcessing.Prohibit`, `XmlResolver = null`) and updated compatibility notes and version fallback (`0.1.9`).

## [0.1.8] - 2026-12-04

### Added
- **Universal Image Formats (`11 / 11` everyday groups):** Added `.heic`, `.heif`, `.avif`, `.jfif`, `.ico` (extracting the largest icon frame), and `.svg` vector-to-raster support (`1024 px` / `2048 px` / `4096 px`).
- **Convert Format Upgrades (`Totool.Core`):** Added `ICO` as a target format and optional `Resolution` scaling (`1080p`, `720p`, `50%`) inside **Convert Format**.
- **PDF Compress to Target Size (`Totool.Core`):** Added `Target File Size (KB / MB)` mode with binary search, progressive downscaling, comma-decimal support, and Never-Grow Guard.
- **Mixed Images + PDFs Merge (`Totool.Core` & `Totool.ShellExtension`):** Combine `.pdf` files and images together in drag-and-drop order with customizable `Image Page Size` (`Match First PDF`, `Fit to Image`, `A4`, `Letter`) and `Image Margin`.
- **Offline OCR (`Totool.Core`):** Added **Extract Text (OCR)** for images and scanned PDFs supporting `.txt` export, **Searchable PDF (.pdf)** with an invisible selectable text layer, and an **OCR Language** picker.

### Improved & Fixed
- **White Background for Transparent → JPEG:** Transparent `.png`, `.svg`, `.ico`, and `.webp` images now composite onto white (`#FFFFFF`) instead of black when exported as `.jpg`.
- **Faster Explorer Right-Click (`Totool.ShellExtension`):** Added short-lived selection caching across subcommands to eliminate redundant COM enumeration on right-click.
- **Instant Checksum Report Save (`Totool.Core` & `Totool`):** Reuses already-computed hashes when saving `.txt` reports instead of hashing large files twice.

## [0.1.7] - 2026-11-29

### Fixed
- **Image EXIF Orientation & Color Management (`Totool.Core`):** `ImageToolHelpers.LoadSoftwareBitmapAsync` now respects EXIF orientation (`ExifOrientationMode.RespectExifOrientation`) and converts to sRGB (`ColorManagementMode.ColorManageToSRgb`), preventing portrait phone photos from being saved sideways.
- **PDF Compress ColorSpace Corruption (`Totool.Core`):** `PdfCompressTool` now sets `/ColorSpace /DeviceRGB`, `/BitsPerComponent 8`, and clears `/DecodeParms`/`/Decode` when writing re-encoded RGB JPEG streams, fixing corrupted grayscale and CMYK PDF images.
- **Image Compress Edge Cases (`Totool.Core`):**
  - Target File Size input now accepts comma decimals (e.g. `1,5 MB`) in addition to dot decimals.
  - Prevents overwriting `.webp` files in-place with JPEG bytes and respects `.bmp`/`.tiff` extensions on overwrite.
- **Image Convert UI (`Totool.Core` & `Totool`):**
  - Changing output format (e.g. `PNG` → `JPEG` or `Pretty Print` → `Minify`) now updates the default output filename extension automatically in `ToolDialogWindow`.
  - Removed the unused `stripMetadata` toggle from `ImageConvertTool`.
- **PDF Error Handling & JPEG Background (`Totool.Core`):**
  - Added `PdfToolHelpers.OpenDocument` so password-protected or corrupted PDFs report a clear error across all PDF tools (`Compress`, `Merge`, `Extract Pages`, `Split All`, `Reverse`, `Rotate`, `Remove Metadata`).
  - `PdfSplitAllTool` now sets a white background when rendering PDF pages to JPEG/PNG.
- **Batch & Settings Reliability (`Totool.Core`):**
  - `BatchToolHelper` now returns a failure result if none of the selected input files exist on disk.
  - `TotoolSettings.Save()` now writes atomically via a temporary file and `File.Move(..., overwrite: true)`.
- **UI Stability (`Totool`):**
  - Wrapped `Clipboard.SetFileDropList` and `Clipboard.SetText` in `try/catch` to prevent unhandled `COMException` crashes when the Windows clipboard is locked.
  - Added `ScrollViewer` + `MaxHeight` (`90%` of work area) to `ToolDialogWindow` so footer buttons remain accessible on smaller/high-DPI screens.
  - Cancelled active `CancellationTokenSource` before disposal on window close.
  - Added an error `MessageBox` in `ToolDialogLauncher` if an unexpected startup failure occurs.
  - Improved `ManagementWindow.RestartExplorer()` to wait briefly for Windows auto-restart before spawning `explorer.exe`.
- **Shell Extension Reliability (`Totool.ShellExtension` & `Totool`):**
  - Added `[PreserveSig]` to `IShellItem.GetDisplayName` and released COM `IShellItem` instances with `Marshal.ReleaseComObject`.
  - Fixed `"Totool • <Category>"` submenu title detection by excluding the universal `"File"` category.
  - Added `--input-file` batch list support when launching more than 20 files (or long paths) so large selections never hit Windows command-line length limits.

### Added
- **Automated Test Suite (`Totool.Tests`):** Added xUnit tests covering `ToolRegistry`, `OutputPathHelper`, `FileChecksumTool`, `JsonFormatTool`, `ZipExtractTool` (including Zip-Slip protection), `ImageResizeTool`, `ImageCompressTool`, `ImageToIcoTool`, `PdfProtectTool`/`PdfUnlockTool`, and `PdfSplitAllTool`.
- **CI Test Gate (`.github/workflows/release.yml`):** Added `dotnet test` to the Release workflow before packaging the MSIX.
