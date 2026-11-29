# Changelog

All notable changes to **Totool** are documented in this file.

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
