using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Totool.Core.Tools.Image;
using Totool.Core.Tools.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Xunit;

namespace Totool.Tests;

public sealed class ImageAndPdfToolTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"TotoolMediaTests_{Guid.NewGuid():N}");

    public ImageAndPdfToolTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private async Task<string> CreateTestPngAsync(string name, uint width = 64, uint height = 40)
    {
        var path = Path.Combine(_tempDir, name);
        var pixels = new byte[4 * width * height];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 40;
            pixels[i + 1] = 160;
            pixels[i + 2] = 60;
            pixels[i + 3] = 255;
        }

        using var bmp = SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            (int)width,
            (int)height,
            BitmapAlphaMode.Premultiplied);

        await using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var ras = fs.AsRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
        encoder.SetSoftwareBitmap(bmp);
        await encoder.FlushAsync();
        return path;
    }

    private string CreateTestPdf(string name, int pages = 3)
    {
        var path = Path.Combine(_tempDir, name);
        using var doc = new PdfDocument();
        for (var i = 0; i < pages; i++)
        {
            var page = doc.AddPage();
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawRectangle(XBrushes.SeaGreen, 20, 20, 100, 100);
        }
        doc.Save(path);
        return path;
    }

    [Fact]
    public async Task ImageResizeAndConvert_ProduceValidOutputDimensions()
    {
        var input = await CreateTestPngAsync("sample.png", 80, 40);
        var resizedPath = Path.Combine(_tempDir, "resized.png");

        var resizeTool = new ImageResizeTool();
        var res = await resizeTool.ExecuteAsync(input, resizedPath, new Dictionary<string, object?>
        {
            ["mode"] = "Presets & Scale",
            ["preset"] = "50% (Half Size)",
            ["scalePercent"] = 50,
        });

        Assert.True(res.Success);
        await using var fs = File.OpenRead(resizedPath);
        using var ras = fs.AsRandomAccessStream();
        var dec = await BitmapDecoder.CreateAsync(ras);
        Assert.Equal(40u, dec.PixelWidth);
        Assert.Equal(20u, dec.PixelHeight);
    }

    [Fact]
    public async Task ImageCompressTool_AcceptsCommaDecimalTargetSize()
    {
        var input = await CreateTestPngAsync("comma.png", 120, 80);
        var output = Path.Combine(_tempDir, "comma_out.png");

        var tool = new ImageCompressTool();
        var res = await tool.ExecuteAsync(input, output, new Dictionary<string, object?>
        {
            ["mode"] = "Target File Size",
            ["targetSizeValue"] = "1,5",
            ["targetSizeUnit"] = "MB",
        });

        Assert.True(res.Success);
        Assert.True(File.Exists(output));
    }

    [Fact]
    public async Task ImageToIcoTool_ProducesValidIcoHeader()
    {
        var input = await CreateTestPngAsync("icon.png", 64, 64);
        var output = Path.Combine(_tempDir, "icon.ico");

        var tool = new ImageToIcoTool();
        var res = await tool.ExecuteAsync(input, output, new Dictionary<string, object?>());

        Assert.True(res.Success);
        var bytes = await File.ReadAllBytesAsync(output);
        Assert.True(bytes.Length > 22);
        Assert.Equal(0, bytes[0]);
        Assert.Equal(0, bytes[1]);
        Assert.Equal(1, bytes[2]); // ICO type = 1
        Assert.Equal(0, bytes[3]);
    }

    [Fact]
    public async Task PdfProtectAndUnlock_RoundTrip_Works()
    {
        var pdf = CreateTestPdf("plain.pdf", 2);
        var protectedPdf = Path.Combine(_tempDir, "protected.pdf");
        var unlockedPdf = Path.Combine(_tempDir, "unlocked.pdf");

        var protect = new PdfProtectTool();
        var res1 = await protect.ExecuteAsync(pdf, protectedPdf, new Dictionary<string, object?>
        {
            ["userPassword"] = "secret123",
        });
        Assert.True(res1.Success);

        // Opening protected PDF with PdfSplitTool should return friendly error
        var split = new PdfSplitTool();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            split.ExecuteAsync(protectedPdf, Path.Combine(_tempDir, "s.pdf"), new Dictionary<string, object?>()));

        var unlock = new PdfUnlockTool();
        var res2 = await unlock.ExecuteAsync(protectedPdf, unlockedPdf, new Dictionary<string, object?>
        {
            ["password"] = "secret123",
        });
        Assert.True(res2.Success);

        using var opened = PdfReader.Open(unlockedPdf, PdfDocumentOpenMode.Import);
        Assert.Equal(2, opened.PageCount);
    }

    [Fact]
    public async Task PdfSplitAll_CreatesOnePdfPerPage()
    {
        var pdf = CreateTestPdf("multi.pdf", 3);
        var folder = Path.Combine(_tempDir, "split_pages");

        var tool = new PdfSplitAllTool();
        var res = await tool.ExecuteAsync(pdf, folder, new Dictionary<string, object?>
        {
            ["format"] = "PDF (1 file per page)",
        });

        Assert.True(res.Success);
        Assert.Equal(3, Directory.GetFiles(folder, "*.pdf").Length);
    }

    [Fact]
    public async Task PdfCompressTool_TargetSize_NeverGrowsAndValidatesInput()
    {
        var pdf = CreateTestPdf("small.pdf", 2);
        var outPdf = Path.Combine(_tempDir, "small_target.pdf");
        var tool = new PdfCompressTool();

        // Invalid target size (0) should fail cleanly
        var bad = await tool.ExecuteAsync(pdf, outPdf, new Dictionary<string, object?>
        {
            ["mode"] = "Target File Size",
            ["targetSizeValue"] = "0",
            ["targetSizeUnit"] = "KB",
        });
        Assert.False(bad.Success);

        // Comma decimal already larger than file -> Never-Grow Guard preserves original size
        var ok = await tool.ExecuteAsync(pdf, outPdf, new Dictionary<string, object?>
        {
            ["mode"] = "Target File Size",
            ["targetSizeValue"] = "1,5",
            ["targetSizeUnit"] = "MB",
        });
        Assert.True(ok.Success);
        Assert.Equal(new FileInfo(pdf).Length, new FileInfo(outPdf).Length);
    }

    [Fact]
    public async Task PdfCompressTool_TargetSize_ShrinksImagePdf()
    {
        // Create a noisy 1200x900 PNG and convert to Lossless PDF so it is large enough to shrink
        var imgPath = Path.Combine(_tempDir, "noisy.png");
        const uint w = 1200, h = 900;
        var pixels = new byte[4 * w * h];
        var rng = new Random(42);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)rng.Next(256);
            pixels[i + 1] = (byte)rng.Next(256);
            pixels[i + 2] = (byte)rng.Next(256);
            pixels[i + 3] = 255;
        }
        using (var bmp = SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            (int)w,
            (int)h,
            BitmapAlphaMode.Premultiplied))
        {
            await using var fs = new FileStream(imgPath, FileMode.Create, FileAccess.Write, FileShare.None);
            using var ras = fs.AsRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
            encoder.SetSoftwareBitmap(bmp);
            await encoder.FlushAsync();
        }

        var pdfPath = Path.Combine(_tempDir, "photo.pdf");
        var toPdf = new ImageToPdfTool();
        var pdfRes = await toPdf.ExecuteAsync(imgPath, pdfPath, new Dictionary<string, object?>
        {
            ["compression"] = "Balanced (Smaller PDF)",
        });
        Assert.True(pdfRes.Success);

        var origBytes = new FileInfo(pdfPath).Length;
        var targetKb = Math.Max(20, (int)(origBytes / 1024 / 3));
        var compressedPath = Path.Combine(_tempDir, "photo_compressed.pdf");

        var compress = new PdfCompressTool();
        var compRes = await compress.ExecuteAsync(pdfPath, compressedPath, new Dictionary<string, object?>
        {
            ["mode"] = "Target File Size",
            ["targetSizeValue"] = targetKb.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["targetSizeUnit"] = "KB",
        });

        Assert.True(compRes.Success);
        Assert.True(compRes.OutputBytes < origBytes);
        using var opened = PdfReader.Open(compressedPath, PdfDocumentOpenMode.Import);
        Assert.Equal(1, opened.PageCount);
    }

    [Fact]
    public async Task HeicAndHeif_RouteToImageTools_MapToJpg_AndBlockOverwrite()
    {
        var toolsForHeic = Totool.Core.ToolRegistry.Default.GetToolsForFile("photo.heic");
        Assert.Contains(toolsForHeic, t => t.Id == ImageCompressTool.ToolId);
        Assert.Contains(toolsForHeic, t => t.Id == ImageResizeTool.ToolId);
        Assert.Contains(toolsForHeic, t => t.Id == ImageConvertTool.ToolId);
        Assert.Contains(toolsForHeic, t => t.Id == ImageTransformTool.ToolId);
        Assert.Contains(toolsForHeic, t => t.Id == ImageStripMetadataTool.ToolId);
        Assert.True(Totool.Core.ToolRegistry.IsDecodeOnlyImageExtension(".heic"));
        Assert.True(Totool.Core.ToolRegistry.IsDecodeOnlyImageExtension(".heif"));

        var emptyOpts = new Dictionary<string, object?>();
        Assert.EndsWith(".jpg", new ImageCompressTool().GetDefaultOutputPath("photo.heic", emptyOpts), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".jpg", new ImageResizeTool().GetDefaultOutputPath("photo.heic", emptyOpts), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".jpg", new ImageTransformTool().GetDefaultOutputPath("photo.heif", emptyOpts), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".jpg", new ImageStripMetadataTool().GetDefaultOutputPath("photo.heic", emptyOpts), StringComparison.OrdinalIgnoreCase);

        // BMP/TIFF should preserve their format on Resize/Rotate/Strip
        Assert.EndsWith(".bmp", new ImageResizeTool().GetDefaultOutputPath("photo.bmp", emptyOpts), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".tiff", new ImageTransformTool().GetDefaultOutputPath("photo.tiff", emptyOpts), StringComparison.OrdinalIgnoreCase);

        // Overwrite guard on decode-only extensions
        var dummyHeic = Path.Combine(_tempDir, "sample.heic");
        await File.WriteAllBytesAsync(dummyHeic, [1, 2, 3]);
        var overwriteRes = await new ImageResizeTool().ExecuteAsync(dummyHeic, dummyHeic, emptyOpts);
        Assert.False(overwriteRes.Success);
        Assert.Contains("cannot be overwritten", overwriteRes.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task JfifAvifAndIcoInput_RouteAndConvertCorrectly()
    {
        var emptyOpts = new Dictionary<string, object?>();
        Assert.Contains(Totool.Core.ToolRegistry.Default.GetToolsForFile("web.avif"), t => t.Id == ImageConvertTool.ToolId);
        Assert.Contains(Totool.Core.ToolRegistry.Default.GetToolsForFile("photo.jfif"), t => t.Id == ImageConvertTool.ToolId);
        Assert.Contains(Totool.Core.ToolRegistry.Default.GetToolsForFile("app.ico"), t => t.Id == ImageConvertTool.ToolId);

        Assert.EndsWith(".avif", new ImageResizeTool().GetDefaultOutputPath("web.avif", emptyOpts), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".jpg", new ImageResizeTool().GetDefaultOutputPath("photo.jfif", emptyOpts), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".png", new ImageResizeTool().GetDefaultOutputPath("app.ico", emptyOpts), StringComparison.OrdinalIgnoreCase);

        // Multi-res ICO -> PNG should extract the largest 256x256 frame
        var srcPng = await CreateTestPngAsync("src_icon.png", 256, 256);
        var icoPath = Path.Combine(_tempDir, "multi.ico");
        var toIco = new ImageToIcoTool();
        Assert.True((await toIco.ExecuteAsync(srcPng, icoPath, emptyOpts)).Success);

        var outPng = Path.Combine(_tempDir, "extracted.png");
        var convert = new ImageConvertTool();
        var convRes = await convert.ExecuteAsync(icoPath, outPng, new Dictionary<string, object?> { ["format"] = "PNG" });
        Assert.True(convRes.Success);

        await using var fs = File.OpenRead(outPng);
        using var ras = fs.AsRandomAccessStream();
        var dec = await BitmapDecoder.CreateAsync(ras);
        Assert.Equal(256u, dec.PixelWidth);
        Assert.Equal(256u, dec.PixelHeight);

        // Convert Format: PNG -> ICO and PNG -> JPEG + 50% resize
        var icoFromConvert = Path.Combine(_tempDir, "via_convert.ico");
        var icoRes = await convert.ExecuteAsync(srcPng, icoFromConvert, new Dictionary<string, object?> { ["format"] = "ICO" });
        Assert.True(icoRes.Success);
        var icoBytes = await File.ReadAllBytesAsync(icoFromConvert);
        Assert.Equal(1, icoBytes[2]);

        var halfJpg = Path.Combine(_tempDir, "half.jpg");
        var halfRes = await convert.ExecuteAsync(srcPng, halfJpg, new Dictionary<string, object?>
        {
            ["format"] = "JPEG",
            ["resize"] = "50% (Half Size)",
            ["quality"] = 80,
        });
        Assert.True(halfRes.Success);
        await using var jfs = File.OpenRead(halfJpg);
        using var jras = jfs.AsRandomAccessStream();
        var jdec = await BitmapDecoder.CreateAsync(jras);
        Assert.Equal(128u, jdec.PixelWidth);
        Assert.Equal(128u, jdec.PixelHeight);
    }

    [Fact]
    public async Task SvgInput_ConvertsToPngAndIco_AndBlocksOverwrite()
    {
        var svgPath = Path.Combine(_tempDir, "logo.svg");
        await File.WriteAllTextAsync(
            svgPath,
            """<svg xmlns="http://www.w3.org/2000/svg" width="120" height="60" viewBox="0 0 120 60"><rect width="120" height="60" fill="#16a34a"/></svg>""");

        var convert = new ImageConvertTool();
        Assert.EndsWith(".png", new ImageResizeTool().GetDefaultOutputPath(svgPath, new Dictionary<string, object?>()), StringComparison.OrdinalIgnoreCase);

        var outPng = Path.Combine(_tempDir, "logo.png");
        var res = await convert.ExecuteAsync(svgPath, outPng, new Dictionary<string, object?> { ["format"] = "PNG" });
        Assert.True(res.Success);

        await using var fs = File.OpenRead(outPng);
        using var ras = fs.AsRandomAccessStream();
        var dec = await BitmapDecoder.CreateAsync(ras);
        Assert.Equal(1024u, dec.PixelWidth);
        Assert.Equal(512u, dec.PixelHeight);

        var outIco = Path.Combine(_tempDir, "logo.ico");
        var icoRes = await convert.ExecuteAsync(svgPath, outIco, new Dictionary<string, object?> { ["format"] = "ICO" });
        Assert.True(icoRes.Success);
        var icoBytes = await File.ReadAllBytesAsync(outIco);
        Assert.Equal(1, icoBytes[2]);

        var overwriteRes = await new ImageResizeTool().ExecuteAsync(svgPath, svgPath, new Dictionary<string, object?>());
        Assert.False(overwriteRes.Success);

        // Transparent SVG -> JPEG should composite onto white (not black) and honor 2048 px svgSize
        var outJpg = Path.Combine(_tempDir, "logo_white.jpg");
        var jpgRes = await convert.ExecuteAsync(svgPath, outJpg, new Dictionary<string, object?>
        {
            ["format"] = "JPEG",
            ["svgSize"] = "2048 px (High)",
        });
        Assert.True(jpgRes.Success);

        await using var svgJpgFs = File.OpenRead(outJpg);
        using var svgJpgRas = svgJpgFs.AsRandomAccessStream();
        var svgJpgDec = await BitmapDecoder.CreateAsync(svgJpgRas);
        Assert.Equal(2048u, svgJpgDec.PixelWidth);
    }

    [Fact]
    public async Task TransparentPngToJpeg_CompositesOntoWhiteBackground()
    {
        var path = Path.Combine(_tempDir, "transparent.png");
        var pixels = new byte[4 * 32 * 32]; // All zeros = 100% transparent
        using (var bmp = SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            32,
            32,
            BitmapAlphaMode.Premultiplied))
        {
            await using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            using var ras = fs.AsRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
            encoder.SetSoftwareBitmap(bmp);
            await encoder.FlushAsync();
        }

        var jpgOut = Path.Combine(_tempDir, "transparent.jpg");
        var res = await new ImageConvertTool().ExecuteAsync(path, jpgOut, new Dictionary<string, object?> { ["format"] = "JPEG" });
        Assert.True(res.Success);

        await using var jfs = File.OpenRead(jpgOut);
        using var jras = jfs.AsRandomAccessStream();
        var jdec = await BitmapDecoder.CreateAsync(jras);
        using var decoded = await jdec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var outPixels = new byte[4 * decoded.PixelWidth * decoded.PixelHeight];
        decoded.CopyToBuffer(outPixels.AsBuffer());
        Assert.True(outPixels[0] >= 250 && outPixels[1] >= 250 && outPixels[2] >= 250);
    }

    [Fact]
    public async Task PdfMergeTool_MixedImagesAndPdfs_RespectsSelectionOrderAndPageSize()
    {
        var merge = new PdfMergeTool();
        Assert.False(merge.SupportsSelection(["a.jpg", "b.png"]));
        Assert.False(merge.SupportsSelection(["only.pdf"]));
        Assert.True(merge.SupportsSelection(["a.pdf", "b.pdf"]));
        Assert.True(merge.SupportsSelection(["receipt.jpg", "invoice.pdf"]));

        // Prefer first PDF stem for default batch output
        var defaultOut = merge.GetDefaultBatchOutputPath(["receipt.jpg", Path.Combine(_tempDir, "invoice.pdf")], new Dictionary<string, object?>());
        Assert.Equal("invoice_merged.pdf", Path.GetFileName(defaultOut));

        var pdf = CreateTestPdf("invoice.pdf", 2);
        var img = await CreateTestPngAsync("receipt.png", 120, 60);
        var mergedPath = Path.Combine(_tempDir, "combined_mixed.pdf");

        var res = await merge.ExecuteBatchAsync(
            [pdf, img],
            mergedPath,
            new Dictionary<string, object?>
            {
                ["imagePageSize"] = "Match First PDF (Recommended)",
                ["imageMargin"] = "Small (20 pt)",
            });

        Assert.True(res.Success);
        using var opened = PdfReader.Open(mergedPath, PdfDocumentOpenMode.Import);
        Assert.Equal(3, opened.PageCount);
        // Image page (120x60 landscape) should match first PDF dimensions rotated to landscape
        Assert.True(opened.Pages[2].Width.Point > opened.Pages[2].Height.Point);
    }

    [Fact]
    public async Task OcrExtractTool_HandlesDefaultPaths_BlankImage_AndSearchablePdf()
    {
        var ocr = new Totool.Core.Tools.Text.OcrExtractTool();
        Assert.EndsWith("_ocr.txt", ocr.GetDefaultOutputPath("scan.png", new Dictionary<string, object?>()), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("_searchable.pdf", ocr.GetDefaultOutputPath("scan.pdf", new Dictionary<string, object?> { ["outputFormat"] = "Searchable PDF (.pdf)" }), StringComparison.OrdinalIgnoreCase);

        // Blank image in .txt mode should return friendly "No readable text" error instead of empty file
        var blankPng = await CreateTestPngAsync("blank.png", 120, 80);
        var txtOut = Path.Combine(_tempDir, "blank_ocr.txt");
        var txtRes = await ocr.ExecuteAsync(blankPng, txtOut, new Dictionary<string, object?> { ["outputFormat"] = "Text File (.txt)" });
        Assert.False(txtRes.Success);
        Assert.Contains("No readable text", txtRes.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // Render a PDF with text -> PNG/PDF -> Searchable PDF should succeed and produce valid PDF
        var pdfWithText = Path.Combine(_tempDir, "hello_text.pdf");
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            using var gfx = XGraphics.FromPdfPage(page);
            // Trigger font resolver via OcrExtractTool or draw simple PDF page, then run Searchable PDF
            gfx.DrawRectangle(XBrushes.White, 0, 0, page.Width.Point, page.Height.Point);
            doc.Save(pdfWithText);
        }

        var searchableOut = Path.Combine(_tempDir, "hello_searchable.pdf");
        var pdfRes = await ocr.ExecuteAsync(pdfWithText, searchableOut, new Dictionary<string, object?>
        {
            ["outputFormat"] = "Searchable PDF (.pdf)",
        });
        Assert.True(pdfRes.Success);
        using var opened = PdfReader.Open(searchableOut, PdfDocumentOpenMode.Import);
        Assert.Equal(1, opened.PageCount);
    }

    [Fact]
    public async Task WebpAndAvif_AllImageActions_WorkEndToEnd()
    {
        // Create a 64x64 PNG with transparent top-left pixel and opaque bottom-right pixel
        var srcPng = Path.Combine(_tempDir, "alpha_src.png");
        var pixels = new byte[4 * 64 * 64];
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                var idx = 4 * (y * 64 + x);
                if (x >= 32 && y >= 32)
                {
                    pixels[idx] = 200;     // B
                    pixels[idx + 1] = 100; // G
                    pixels[idx + 2] = 40;  // R
                    pixels[idx + 3] = 255; // A (opaque)
                }
            }
        }

        using (var bmp = SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            64,
            64,
            BitmapAlphaMode.Premultiplied))
        {
            await using var fs = new FileStream(srcPng, FileMode.Create, FileAccess.Write, FileShare.None);
            using var ras = fs.AsRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
            encoder.SetSoftwareBitmap(bmp);
            await encoder.FlushAsync();
        }

        var convert = new ImageConvertTool();
        var compress = new ImageCompressTool();
        var resize = new ImageResizeTool();
        var transform = new ImageTransformTool();
        var strip = new ImageStripMetadataTool();
        var toIco = new ImageToIcoTool();
        var toPdf = new ImageToPdfTool();

        foreach (var (formatName, ext) in new[] { ("WEBP", ".webp"), ("AVIF", ".avif") })
        {
            var convertedPath = Path.Combine(_tempDir, $"sample{ext}");
            Assert.EndsWith(ext, convert.GetDefaultOutputPath(srcPng, new Dictionary<string, object?> { ["format"] = formatName }), StringComparison.OrdinalIgnoreCase);

            var convRes = await convert.ExecuteAsync(srcPng, convertedPath, new Dictionary<string, object?>
            {
                ["format"] = formatName,
                ["quality"] = 85,
            });
            Assert.True(convRes.Success, convRes.ErrorMessage);
            Assert.True(new FileInfo(convertedPath).Length > 0);

            // Preview must work for WebP and AVIF without Store codecs
            var preview = await convert.GeneratePreviewAsync(srcPng, new Dictionary<string, object?> { ["format"] = formatName });
            Assert.NotNull(preview);
            Assert.NotEmpty(preview!.PreviewImageBytes!);

            // Verify alpha preservation when decoding back via Convert -> PNG
            var roundTripPng = Path.Combine(_tempDir, $"roundtrip_{formatName}.png");
            var rtRes = await convert.ExecuteAsync(convertedPath, roundTripPng, new Dictionary<string, object?> { ["format"] = "PNG" });
            Assert.True(rtRes.Success, rtRes.ErrorMessage);
            await using (var rtFs = File.OpenRead(roundTripPng))
            using (var rtRas = rtFs.AsRandomAccessStream())
            {
                var rtDec = await BitmapDecoder.CreateAsync(rtRas);
                Assert.Equal(64u, rtDec.PixelWidth);
                Assert.Equal(64u, rtDec.PixelHeight);
                using var decoded = await rtDec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
                var decodedPixels = new byte[4 * 64 * 64];
                decoded.CopyToBuffer(decodedPixels.AsBuffer());
                Assert.True(decodedPixels[3] <= 5); // Top-left remains transparent
                Assert.True(decodedPixels[4 * (48 * 64 + 48) + 3] >= 250); // Bottom-right remains opaque
            }

            // Default output paths preserve .webp / .avif
            Assert.EndsWith(ext, compress.GetDefaultOutputPath(convertedPath, new Dictionary<string, object?>()), StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith(ext, resize.GetDefaultOutputPath(convertedPath, new Dictionary<string, object?>()), StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith(ext, transform.GetDefaultOutputPath(convertedPath, new Dictionary<string, object?>()), StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith(ext, strip.GetDefaultOutputPath(convertedPath, new Dictionary<string, object?>()), StringComparison.OrdinalIgnoreCase);

            // Compress
            var compOut = Path.Combine(_tempDir, $"comp{ext}");
            var compRes = await compress.ExecuteAsync(convertedPath, compOut, new Dictionary<string, object?> { ["quality"] = 60 });
            Assert.True(compRes.Success, compRes.ErrorMessage);

            // Resize (50%)
            var resizeOut = Path.Combine(_tempDir, $"resized{ext}");
            var resizeRes = await resize.ExecuteAsync(convertedPath, resizeOut, new Dictionary<string, object?> { ["preset"] = "50% (Half Size)" });
            Assert.True(resizeRes.Success, resizeRes.ErrorMessage);
            var resizedPng = Path.Combine(_tempDir, $"resized_{formatName}.png");
            Assert.True((await convert.ExecuteAsync(resizeOut, resizedPng, new Dictionary<string, object?> { ["format"] = "PNG" })).Success);
            await using (var rFs = File.OpenRead(resizedPng))
            using (var rRas = rFs.AsRandomAccessStream())
            {
                var rDec = await BitmapDecoder.CreateAsync(rRas);
                Assert.Equal((32u, 32u), (rDec.PixelWidth, rDec.PixelHeight));
            }

            // Rotate / Flip
            var rotOut = Path.Combine(_tempDir, $"rot{ext}");
            var rotRes = await transform.ExecuteAsync(convertedPath, rotOut, new Dictionary<string, object?> { ["actions"] = "↻ Rotate Right" });
            Assert.True(rotRes.Success, rotRes.ErrorMessage);

            // Strip Metadata
            var cleanOut = Path.Combine(_tempDir, $"clean{ext}");
            var cleanRes = await strip.ExecuteAsync(convertedPath, cleanOut, new Dictionary<string, object?>());
            Assert.True(cleanRes.Success, cleanRes.ErrorMessage);

            // Convert to ICO & PDF
            var icoOut = Path.Combine(_tempDir, $"from_{formatName}.ico");
            Assert.True((await toIco.ExecuteAsync(convertedPath, icoOut, new Dictionary<string, object?>())).Success);
            var pdfOut = Path.Combine(_tempDir, $"from_{formatName}.pdf");
            Assert.True((await toPdf.ExecuteAsync(convertedPath, pdfOut, new Dictionary<string, object?>())).Success);
        }
    }

    [Fact]
    public async Task ExtendedMagickFormats_ConvertRoundTrip_AndProtectDecodeOnlyMasters()
    {
        var srcPng = await CreateTestPngAsync("magick_src.png", 64, 48);
        var convert = new ImageConvertTool();
        var resize = new ImageResizeTool();
        var emptyOpts = new Dictionary<string, object?>();

        // Decode-only layered & Camera RAW routing + overwrite guard
        Assert.EndsWith(".png", resize.GetDefaultOutputPath("design.psd", emptyOpts), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".png", resize.GetDefaultOutputPath("canvas.psb", emptyOpts), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".jpg", resize.GetDefaultOutputPath("raw.dng", emptyOpts), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".jpg", resize.GetDefaultOutputPath("raw.cr2", emptyOpts), StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".jpg", resize.GetDefaultOutputPath("raw.nef", emptyOpts), StringComparison.OrdinalIgnoreCase);

        var psdPath = Path.Combine(_tempDir, "design.psd");
        await File.WriteAllBytesAsync(psdPath, [1, 2, 3]);
        var psdOverwrite = await resize.ExecuteAsync(psdPath, psdPath, emptyOpts);
        Assert.False(psdOverwrite.Success);
        Assert.Contains("cannot be overwritten", psdOverwrite.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // New Convert Format targets (JXL & TGA) round-trip
        foreach (var (formatName, ext) in new[] { ("JXL", ".jxl"), ("TGA", ".tga") })
        {
            var encodedPath = Path.Combine(_tempDir, $"out{ext}");
            var convRes = await convert.ExecuteAsync(srcPng, encodedPath, new Dictionary<string, object?>
            {
                ["format"] = formatName,
                ["quality"] = 85,
            });
            Assert.True(convRes.Success, convRes.ErrorMessage);
            Assert.True(new FileInfo(encodedPath).Length > 0);

            var preview = await convert.GeneratePreviewAsync(srcPng, new Dictionary<string, object?> { ["format"] = formatName });
            Assert.NotNull(preview);
            Assert.NotEmpty(preview!.PreviewImageBytes!);

            // Resize preserving extension (.jxl / .tga)
            var resizedPath = Path.Combine(_tempDir, $"resized{ext}");
            Assert.EndsWith(ext, resize.GetDefaultOutputPath(encodedPath, emptyOpts), StringComparison.OrdinalIgnoreCase);
            var resizeRes = await resize.ExecuteAsync(encodedPath, resizedPath, new Dictionary<string, object?> { ["preset"] = "50% (Half Size)" });
            Assert.True(resizeRes.Success, resizeRes.ErrorMessage);

            var checkPng = Path.Combine(_tempDir, $"check_{formatName}.png");
            Assert.True((await convert.ExecuteAsync(resizedPath, checkPng, new Dictionary<string, object?> { ["format"] = "PNG" })).Success);
            await using var fs = File.OpenRead(checkPng);
            using var ras = fs.AsRandomAccessStream();
            var dec = await BitmapDecoder.CreateAsync(ras);
            Assert.Equal((32u, 24u), (dec.PixelWidth, dec.PixelHeight));
        }
    }

    [Fact]
    public async Task ImageCompressTool_TargetSizeResize_ReportsDimensionNotice()
    {
        // Create a noisy 256x256 JPEG (>15 KB) and compress to a 3 KB target so downscaling triggers
        var noisyPng = Path.Combine(_tempDir, "noisy.png");
        var rng = new Random(42);
        var pixels = new byte[4 * 256 * 256];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)rng.Next(256);
            pixels[i + 1] = (byte)rng.Next(256);
            pixels[i + 2] = (byte)rng.Next(256);
            pixels[i + 3] = 255;
        }

        using (var bmp = SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            256,
            256,
            BitmapAlphaMode.Premultiplied))
        {
            await using var fs = new FileStream(noisyPng, FileMode.Create, FileAccess.Write, FileShare.None);
            using var ras = fs.AsRandomAccessStream();
            var enc = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
            enc.SetSoftwareBitmap(bmp);
            await enc.FlushAsync();
        }

        var compress = new ImageCompressTool();
        var outPng = Path.Combine(_tempDir, "noisy_target.png");
        var res = await compress.ExecuteAsync(noisyPng, outPng, new Dictionary<string, object?>
        {
            ["targetSizeValue"] = "3",
            ["targetSizeUnit"] = "KB",
        });

        Assert.True(res.Success, res.ErrorMessage);
        Assert.False(string.IsNullOrWhiteSpace(res.Notice));
        Assert.Contains("Resized from 256×256 to", res.Notice, StringComparison.OrdinalIgnoreCase);
    }
}
