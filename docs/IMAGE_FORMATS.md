# Supported Image Formats & Capabilities

Totool supports **48 image file extensions** across everyday consumer photos, web/developer assets, layered design masters, VFX/HDR frames, and Camera RAW negatives — all processed **100% offline** on your PC.

Totool uses two local imaging engines:
1. **Windows Imaging Component (WIC):** Fast native decoding/encoding for `.png`, `.jpg`, `.bmp`, `.tiff`, `.gif` (plus `.heic`/`.heif`, `.ico`, `.jfif` decoding).
2. **`Magick.NET-Q8-x64` (`ImageMagick`) + `Svg`:** Built-in offline decoding/encoding for `.webp`, `.avif`, `.jxl`, `.svg`, `.psd`, `.exr`, `.tga`, `.dds`, Camera RAWs, and more — no external Store codecs needed for WebP/AVIF/JXL/RAW.

---

## Quick Legend

- **Read + Write (Format-Preserving):** Can be compressed, resized, rotated/flipped, and metadata-stripped while keeping the **same file extension** (and allows **Overwrite original file**).
- **Decode-Only (Protected from In-Place Overwrite):** Can be inspected, resized, compressed, rotated, converted, OCR'd, or turned into PDF/ICO, **but cannot overwrite the original file**. Totool automatically chooses a safe output extension (`.png` or `.jpg`) so you never corrupt containers, vectors, layered masters, or RAW negatives.

---

## 1. Everyday & Web Formats

| Extension(s) | Mode | Default Save-As Format | What Can Be Done | What Cannot Be Done & Why |
| :--- | :--- | :--- | :--- | :--- |
| **`.png`** | Read + Write | `.png` | All actions (Compress, Resize, Convert, Rotate/Flip, Strip Metadata, PDF, ICO, OCR, Hash). Preserves transparency. | PNG is lossless, so **Compress** won't shrink photos much (Never-Grow Guard keeps original if larger). Convert to `JPEG`/`WEBP`/`AVIF` for smaller photo sizes. |
| **`.jpg` / `.jpeg`** | Read + Write | `.jpg` | All actions (including Target KB/MB compression and in-place overwrite). | Does not support transparency (transparent sources converted to `.jpg` composite onto white). |
| **`.webp`** | Read + Write | `.webp` | All actions (including `Convert Format → WEBP`, Target KB/MB compression, transparency, EXIF inspection, and in-place overwrite). | Animated `.webp` sequences are flattened to a single static frame during pixel editing. |
| **`.avif`** | Read + Write | `.avif` | All actions (including `Convert Format → AVIF`, Target KB/MB compression, transparency, EXIF inspection, and in-place overwrite). | AVIF encoding is slower than JPEG/WebP on very large 4K+ images due to AV1 compression complexity. |
| **`.jxl`** | Read + Write | `.jxl` | All actions (including `Convert Format → JXL`, quality compression, transparency, and in-place overwrite). | Windows File Explorer thumbnails may require a separate JXL shell thumbnail handler, though Totool previews and converts `.jxl` directly. |
| **`.apng`** | Read + Write | `.apng` | All actions as a raster image. | Animation frames are flattened to frame 0 when edited or re-encoded. |
| **`.qoi`** | Read + Write | `.qoi` | All actions (fast lossless read/write). | No EXIF metadata container support (clean pixel write only). |
| **`.bmp`** | Read + Write *(Resize/Rotate/Strip)* | `.bmp` *(Compress → `.jpg`)* | All actions. **Compress** defaults to `.jpg` for real size reduction. | Uncompressed format — saving as `.bmp` does not shrink file size. |
| **`.tiff` / `.tif`** | Read + Write *(Resize/Rotate/Strip)* | `.tiff` *(Compress → `.jpg`)* | All actions. **Compress** defaults to `.jpg`. | Multi-page `.tiff` files process the first frame only. |
| **`.gif`** | Read + Write | `.gif` | All actions as a static raster image. | Animated GIFs flatten to the first frame on edit/convert (no multi-frame GIF animation editing). |
| **`.jfif`** | **Decode-Only** | `.jpg` | Resize, Compress, Rotate/Flip, Convert Format, Strip Metadata, PDF, ICO, OCR. | **Protected from in-place overwrite:** `.jfif` is a JPEG variant with no dedicated WIC encoder; Totool writes standard `.jpg` so every app opens it cleanly. |
| **`.heic` / `.heif`** | **Decode-Only** | `.jpg` | All actions (outputs `.jpg` or any Convert Format target). | **Protected from in-place overwrite:** Windows WIC provides decode-only support (and requires Microsoft's free *HEIF Image Extensions* from the Microsoft Store). Overwriting `.heic` with JPEG bytes would break the file. |
| **`.ico`** | **Decode-Only** | `.png` | Extracts the largest icon frame (up to `256×256`) and runs all actions (Convert, Resize, Compress, PDF, OCR, etc.). | **Protected from in-place overwrite:** `.ico` is a multi-resolution icon container; overwriting it with one bitmap would destroy the other sizes. Use **Convert to ICO** to create multi-size icons. |
| **`.svg`** | **Decode-Only** | `.png` | Rasterizes vector graphics at `1024 px`, `2048 px`, or `4096 px` and runs all raster actions (Convert to PNG/JPG/WebP/ICO/PDF, Resize, etc.). | **Protected from in-place overwrite & cannot export raster → true SVG:** `.svg` is XML vector markup; overwriting it with pixels would destroy vector scalability. |

---

## 2. Developer, Game & Graphics Formats

| Extension(s) | Mode | Default Save-As Format | What Can Be Done | What Cannot Be Done & Why |
| :--- | :--- | :--- | :--- | :--- |
| **`.tga`** | Read + Write | `.tga` | All actions (including `Convert Format → TGA`, Resize, Rotate, Compress, PDF, ICO). | Headerless format — no EXIF metadata container. |
| **`.dds`** | Read + Write | `.dds` | All actions (DirectX texture read/write, Resize, Rotate, Convert to PNG/TGA/WebP/etc.). | Mipmap chains and specialized cubemap/BC7 block layouts are flattened to a standard 2D texture on re-encode. |
| **`.ppm` / `.pgm` / `.pbm` / `.pnm` / `.pam`** | Read + Write | Same extension | All actions (Netpbm ASCII/binary raster processing & format conversion). | `.pbm` is strictly 1-bit black-and-white; color pixels quantize to 1-bit if written back to `.pbm`. |
| **`.xbm` / `.xpm`** | Read + Write | Same extension | All actions (C/X11 bitmap/pixmap assets). | `.xbm` is 1-bit monochrome; color/alpha is lost if saved back to `.xbm`. |
| **`.wbmp`** | Read + Write | `.wbmp` | All actions. | 1-bit monochrome wireless bitmap — color is quantized to black/white. |
| **`.pcx` / `.sgi` / `.ras`** | Read + Write | Same extension | All actions (legacy raster conversion, resize, rotate, PDF, ICO). | No EXIF metadata container; legacy color-depth limits apply when saving back to `.pcx`. |

---

## 3. Pro, Layered, VFX, Scientific & Camera RAW Formats

| Extension(s) | Mode | Default Save-As Format | What Can Be Done | What Cannot Be Done & Why |
| :--- | :--- | :--- | :--- | :--- |
| **`.psd` / `.psb`** | **Decode-Only** | `.png` | Reads the flattened composite image for Resize, Compress, Rotate/Flip, Convert (`PNG`, `JPG`, `WEBP`, `AVIF`, `PDF`, `ICO`), and OCR. | **Protected from in-place overwrite:** Overwriting a `.psd`/`.psb` with a single raster bitmap would permanently destroy Photoshop layers, masks, smart objects, and text layers. |
| **`.exr` / `.hdr`** | Read + Write | `.exr` / `.hdr` | All actions (Convert to PNG/JPG/WebP/AVIF, Resize, Rotate, PDF, etc.). | **8-bit sRGB pipeline:** Totool processes pixels internally as 8-bit sRGB (`Bgra8`), so 16-bit/32-bit float HDR dynamic range and multi-pass AOV channels are tone-mapped/flattened to standard sRGB. |
| **`.jp2` / `.j2k` / `.j2c`** | Read + Write | Same extension | All actions (JPEG 2000 read/write, Resize, Rotate, Convert). | Geospatial GeoJP2 projection tags are stripped when re-encoded as standard raster pixels. |
| **`.fits` / `.fit`** | Read + Write | Same extension | Basic raster viewing, conversion to PNG/JPG/PDF, Resize, Rotate. | 16/32-bit scientific pixel precision and astronomical FITS header tables are converted to 8-bit sRGB on pixel decode. |
| **`.dng`, `.cr2`, `.cr3`, `.nef`, `.arw`, `.raf`, `.orf`, `.rw2`, `.pef`** | **Decode-Only** | `.jpg` | Decode & export Camera RAW photos to `JPEG`, `PNG`, `WEBP`, `AVIF`, `PDF`, etc.; Resize, Rotate, Strip Metadata, OCR, Checksum. | **Protected from in-place overwrite (`W=False`):** Camera RAW files are sensor negatives with no RAW encoder; Totool never modifies RAW originals and always saves a new processed file (default `.jpg`). |

---

## Summary of `Convert Format` Target Outputs

While Totool can **read** all **48 extensions** above, the **Convert Format** target dropdown is kept clean with the **10 most practical output formats**:

`PNG` • `JPEG` • `WEBP` • `AVIF` • `JXL` • `BMP` • `TIFF` • `GIF` • `TGA` • `ICO`

- **Supports Alpha Transparency:** `PNG`, `WEBP`, `AVIF`, `JXL`, `TGA`, `ICO`
- **Composites Transparent Backgrounds onto White:** `JPEG` (and `BMP`)
- **Includes Quality Slider (`10–100`):** `JPEG`, `WEBP`, `AVIF`, `JXL`
