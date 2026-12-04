using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using Totool.Core.Abstractions;
using Totool.Core.Tools.Image;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;
using SharpPdfDocument = PdfSharp.Pdf.PdfDocument;
using WinPdfDocument = Windows.Data.Pdf.PdfDocument;

namespace Totool.Core.Tools.Text;

public sealed class OcrExtractTool : ITool, IToolPreview
{
    public const string ToolId = "text.ocr";

    private static readonly IReadOnlyList<string> AllSupportedExtensions =
        [".pdf", .. ImageToolHelpers.SupportedExtensions];

    private static readonly object FontLock = new();
    private static bool _fontResolverInitialized;

    public string Id => ToolId;
    public string Category => "Text";
    public string Name => "Extract Text (OCR)";
    public string Description => "Extract text offline from images or scanned PDFs into a .txt file or Searchable PDF.";
    public bool HasVisualPreview => false;
    public bool SupportsOverwrite => false;

    public IReadOnlyList<string> SupportedExtensions => AllSupportedExtensions;

    public IReadOnlyList<ToolOptionDescriptor> Options { get; } = BuildOptions();

    private static IReadOnlyList<ToolOptionDescriptor> BuildOptions()
    {
        var languages = new List<string> { "Auto (System Language)" };
        foreach (var lang in OcrEngine.AvailableRecognizerLanguages)
        {
            if (!languages.Contains(lang.DisplayName, StringComparer.OrdinalIgnoreCase))
            {
                languages.Add(lang.DisplayName);
            }
        }

        return
        [
            new()
            {
                Id = "outputFormat",
                Label = "Output Format",
                Kind = ToolOptionKind.Dropdown,
                DefaultValue = "Text File (.txt)",
                Choices = ["Text File (.txt)", "Searchable PDF (.pdf)"],
            },
            new()
            {
                Id = "language",
                Label = "OCR Language",
                Kind = ToolOptionKind.Dropdown,
                DefaultValue = "Auto (System Language)",
                Choices = languages,
            },
        ];
    }

    public string GetDefaultOutputPath(string inputPath, IReadOnlyDictionary<string, object?> options)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(inputPath);
        var format = ToolOptionHelper.GetString(options, "outputFormat", "Text File (.txt)");
        var isPdfOut = format.StartsWith("Searchable PDF", StringComparison.OrdinalIgnoreCase);
        var fileName = isPdfOut ? $"{stem}_searchable.pdf" : $"{stem}_ocr.txt";
        return OutputPathHelper.GetUniqueFilePath(Path.Combine(dir, fileName));
    }

    public async Task<ToolExecutionResult> ExecuteAsync(
        string inputPath,
        string outputPath,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return ToolExecutionResult.Fail($"Input file not found: {inputPath}");
        }

        var languageChoice = ToolOptionHelper.GetString(options, "language", "Auto (System Language)");
        var engine = CreateOcrEngine(languageChoice);
        if (engine is null)
        {
            return ToolExecutionResult.Fail(
                "No Windows OCR language pack is installed. Add a language (such as English) in Windows Settings -> Time & language.");
        }

        var originalBytes = new FileInfo(inputPath).Length;
        var format = ToolOptionHelper.GetString(options, "outputFormat", "Text File (.txt)");
        var isSearchablePdf = format.StartsWith("Searchable PDF", StringComparison.OrdinalIgnoreCase);
        var isPdfInput = string.Equals(Path.GetExtension(inputPath), ".pdf", StringComparison.OrdinalIgnoreCase);

        try
        {
            if (isSearchablePdf)
            {
                EnsureFontResolver();
                using var outDoc = new SharpPdfDocument();

                if (isPdfInput)
                {
                    var pdfDoc = await OpenWindowsPdfAsync(inputPath).ConfigureAwait(false);
                    var pageCount = Math.Max(1u, pdfDoc.PageCount);
                    for (uint i = 0; i < pdfDoc.PageCount; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var (bitmap, widthPt, heightPt) = await RenderPdfPageToBitmapAsync(pdfDoc, i, cancellationToken).ConfigureAwait(false);
                        using (bitmap)
                        {
                            await AddSearchablePageAsync(outDoc, engine, bitmap, widthPt, heightPt, cancellationToken).ConfigureAwait(false);
                        }
                        progress?.Report(0.85 * ((i + 1) / (double)pageCount));
                    }
                }
                else
                {
                    using var bitmap = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
                    var widthPt = bitmap.PixelWidth * 0.75;
                    var heightPt = bitmap.PixelHeight * 0.75;
                    await AddSearchablePageAsync(outDoc, engine, bitmap, widthPt, heightPt, cancellationToken).ConfigureAwait(false);
                    progress?.Report(0.85);
                }

                var outputBytes = await ToolOptionHelper.WriteAtomicAsync(
                    outputPath,
                    stream =>
                    {
                        outDoc.Save(stream, closeStream: false);
                        return Task.CompletedTask;
                    },
                    cancellationToken).ConfigureAwait(false);

                progress?.Report(1.0);
                return ToolExecutionResult.Ok(outputPath, originalBytes, outputBytes);
            }

            // Text File (.txt) mode
            var sb = new StringBuilder();
            if (isPdfInput)
            {
                var pdfDoc = await OpenWindowsPdfAsync(inputPath).ConfigureAwait(false);
                var pageCount = Math.Max(1u, pdfDoc.PageCount);
                for (uint i = 0; i < pdfDoc.PageCount; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var (bitmap, _, _) = await RenderPdfPageToBitmapAsync(pdfDoc, i, cancellationToken).ConfigureAwait(false);
                    OcrResult ocrResult;
                    using (bitmap)
                    {
                        ocrResult = await RecognizeClampedAsync(engine, bitmap, cancellationToken).ConfigureAwait(false);
                    }

                    if (pdfDoc.PageCount > 1)
                    {
                        if (sb.Length > 0) sb.AppendLine();
                        sb.AppendLine(CultureInfo.InvariantCulture, $"--- Page {i + 1} ---");
                    }

                    if (!string.IsNullOrWhiteSpace(ocrResult.Text))
                    {
                        sb.AppendLine(ocrResult.Text.Trim());
                    }

                    progress?.Report(0.9 * ((i + 1) / (double)pageCount));
                }
            }
            else
            {
                using var bitmap = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
                var ocrResult = await RecognizeClampedAsync(engine, bitmap, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(ocrResult.Text))
                {
                    sb.AppendLine(ocrResult.Text.Trim());
                }
                progress?.Report(0.9);
            }

            var extracted = sb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(extracted))
            {
                return ToolExecutionResult.Fail("No readable text was detected in this file.");
            }

            var textBytes = Encoding.UTF8.GetBytes(extracted);
            var outTextBytes = await ToolOptionHelper.WriteAtomicAsync(
                outputPath,
                stream => stream.WriteAsync(textBytes, cancellationToken).AsTask(),
                cancellationToken).ConfigureAwait(false);

            progress?.Report(1.0);
            return ToolExecutionResult.Ok(outputPath, originalBytes, outTextBytes);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ToolExecutionResult.Fail(ex.Message);
        }
    }

    public async Task<ToolPreviewResult?> GeneratePreviewAsync(
        string inputPath,
        IReadOnlyDictionary<string, object?> options,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(inputPath))
        {
            return null;
        }

        var languageChoice = ToolOptionHelper.GetString(options, "language", "Auto (System Language)");
        var engine = CreateOcrEngine(languageChoice);
        if (engine is null)
        {
            return new ToolPreviewResult
            {
                SummaryText = "No Windows OCR language pack installed",
            };
        }

        try
        {
            var isPdfInput = string.Equals(Path.GetExtension(inputPath), ".pdf", StringComparison.OrdinalIgnoreCase);
            OcrResult ocr;
            string scopeLabel;

            if (isPdfInput)
            {
                var pdfDoc = await OpenWindowsPdfAsync(inputPath).ConfigureAwait(false);
                if (pdfDoc.PageCount == 0)
                {
                    return new ToolPreviewResult { SummaryText = "PDF has 0 pages" };
                }

                var (bitmap, _, _) = await RenderPdfPageToBitmapAsync(pdfDoc, 0, cancellationToken).ConfigureAwait(false);
                using (bitmap)
                {
                    ocr = await RecognizeClampedAsync(engine, bitmap, cancellationToken).ConfigureAwait(false);
                }
                scopeLabel = pdfDoc.PageCount > 1 ? $"Page 1 of {pdfDoc.PageCount}" : "1 page";
            }
            else
            {
                using var bitmap = await ImageToolHelpers.LoadSoftwareBitmapAsync(inputPath, cancellationToken).ConfigureAwait(false);
                ocr = await RecognizeClampedAsync(engine, bitmap, cancellationToken).ConfigureAwait(false);
                scopeLabel = "Image";
            }

            var wordCount = ocr.Lines.Sum(l => l.Words.Count);
            var summary = wordCount == 0
                ? $"{scopeLabel} • No text detected ({engine.RecognizerLanguage.DisplayName})"
                : $"{scopeLabel} • ~{wordCount} word(s) detected ({engine.RecognizerLanguage.DisplayName})";

            return new ToolPreviewResult { SummaryText = summary };
        }
        catch (Exception ex)
        {
            return new ToolPreviewResult { SummaryText = ex.Message };
        }
    }

    private static OcrEngine? CreateOcrEngine(string languageChoice)
    {
        if (!string.IsNullOrWhiteSpace(languageChoice)
            && !string.Equals(languageChoice, "Auto (System Language)", StringComparison.OrdinalIgnoreCase))
        {
            var matched = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(
                l => string.Equals(l.DisplayName, languageChoice, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                var selected = OcrEngine.TryCreateFromLanguage(matched);
                if (selected is not null)
                {
                    return selected;
                }
            }
        }

        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is not null)
        {
            return engine;
        }

        var available = OcrEngine.AvailableRecognizerLanguages;
        var fallback = available.Count > 0 ? available[0] : null;
        return fallback is not null ? OcrEngine.TryCreateFromLanguage(fallback) : null;
    }

    private static async Task<WinPdfDocument> OpenWindowsPdfAsync(string inputPath)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(inputPath);
            return await WinPdfDocument.LoadFromFileAsync(file);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                "This PDF is password-protected or corrupted. Use \"Remove Password\" first if it is encrypted.",
                ex);
        }
    }

    private static async Task<(SoftwareBitmap Bitmap, double WidthPt, double HeightPt)> RenderPdfPageToBitmapAsync(
        WinPdfDocument pdfDoc,
        uint pageIndex,
        CancellationToken cancellationToken)
    {
        using var page = pdfDoc.GetPage(pageIndex);
        var widthPt = page.Size.Width * 0.75;
        var heightPt = page.Size.Height * 0.75;

        const double dpiScale = 200.0 / 96.0;
        var targetW = page.Size.Width * dpiScale;
        var targetH = page.Size.Height * dpiScale;
        var maxDim = (double)OcrEngine.MaxImageDimension;
        if (targetW > maxDim || targetH > maxDim)
        {
            var clampScale = Math.Min(maxDim / targetW, maxDim / targetH);
            targetW *= clampScale;
            targetH *= clampScale;
        }

        var renderOptions = new PdfPageRenderOptions
        {
            DestinationWidth = Math.Max(1u, (uint)Math.Round(targetW)),
            DestinationHeight = Math.Max(1u, (uint)Math.Round(targetH)),
            BitmapEncoderId = BitmapEncoder.PngEncoderId,
            BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255),
        };

        using var ras = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(ras, renderOptions).AsTask(cancellationToken).ConfigureAwait(false);
        ras.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(ras).AsTask(cancellationToken).ConfigureAwait(false);
        var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied)
            .AsTask(cancellationToken).ConfigureAwait(false);

        return (bitmap, widthPt, heightPt);
    }

    private static async Task<OcrResult> RecognizeClampedAsync(
        OcrEngine engine,
        SoftwareBitmap bitmap,
        CancellationToken cancellationToken)
    {
        var maxDim = OcrEngine.MaxImageDimension;
        if (bitmap.PixelWidth <= maxDim && bitmap.PixelHeight <= maxDim)
        {
            return await engine.RecognizeAsync(bitmap).AsTask(cancellationToken).ConfigureAwait(false);
        }

        var scale = Math.Min(maxDim / (double)bitmap.PixelWidth, maxDim / (double)bitmap.PixelHeight);
        var targetW = Math.Max(1u, (uint)Math.Round(bitmap.PixelWidth * scale));
        var targetH = Math.Max(1u, (uint)Math.Round(bitmap.PixelHeight * scale));
        using var resized = await ImageToolHelpers.TransformAsync(bitmap, targetW, targetH, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return await engine.RecognizeAsync(resized).AsTask(cancellationToken).ConfigureAwait(false);
    }

    private static async Task AddSearchablePageAsync(
        SharpPdfDocument outDoc,
        OcrEngine engine,
        SoftwareBitmap bitmap,
        double widthPt,
        double heightPt,
        CancellationToken cancellationToken)
    {
        // Run OCR on a clamped copy if needed, keeping track of OCR pixel space for bounding-box scaling.
        var maxDim = OcrEngine.MaxImageDimension;
        SoftwareBitmap ocrBitmap = bitmap;
        SoftwareBitmap? clamped = null;
        if (bitmap.PixelWidth > maxDim || bitmap.PixelHeight > maxDim)
        {
            var clampScale = Math.Min(maxDim / (double)bitmap.PixelWidth, maxDim / (double)bitmap.PixelHeight);
            clamped = await ImageToolHelpers.TransformAsync(
                bitmap,
                Math.Max(1u, (uint)Math.Round(bitmap.PixelWidth * clampScale)),
                Math.Max(1u, (uint)Math.Round(bitmap.PixelHeight * clampScale)),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            ocrBitmap = clamped;
        }

        var ocrW = Math.Max(1, ocrBitmap.PixelWidth);
        var ocrH = Math.Max(1, ocrBitmap.PixelHeight);

        OcrResult ocrResult;
        try
        {
            ocrResult = await engine.RecognizeAsync(ocrBitmap).AsTask(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            clamped?.Dispose();
        }

        var page = outDoc.AddPage();
        page.Width = XUnit.FromPoint(Math.Max(1, widthPt));
        page.Height = XUnit.FromPoint(Math.Max(1, heightPt));

        var scaleX = page.Width.Point / ocrW;
        var scaleY = page.Height.Point / ocrH;

        var encodedBytes = await ImageToolHelpers.EncodeAsync(bitmap, ".jpg", 88, cancellationToken).ConfigureAwait(false);

        using var gfx = XGraphics.FromPdfPage(page);

        // Draw recognized words first underneath the opaque page image so text is invisible yet selectable/searchable.
        var fontCache = new Dictionary<double, XFont>();
        foreach (var line in ocrResult.Lines)
        {
            foreach (var word in line.Words)
            {
                if (string.IsNullOrWhiteSpace(word.Text))
                {
                    continue;
                }

                var rect = word.BoundingRect;
                var fontSize = Math.Round(Math.Clamp(rect.Height * scaleY * 0.85, 4.0, 72.0), 1);
                if (!fontCache.TryGetValue(fontSize, out var font))
                {
                    font = new XFont("Arial", fontSize, XFontStyleEx.Regular);
                    fontCache[fontSize] = font;
                }
                var x = rect.X * scaleX;
                var baselineY = (rect.Y + rect.Height * 0.85) * scaleY;
                gfx.DrawString(word.Text, font, XBrushes.Black, new XPoint(x, baselineY));
            }
        }

        using var imgStream = new MemoryStream(encodedBytes, 0, encodedBytes.Length, writable: false, publiclyVisible: true);
        using var xImg = XImage.FromStream(imgStream);
        gfx.DrawImage(xImg, 0, 0, page.Width.Point, page.Height.Point);
    }

    private static void EnsureFontResolver()
    {
        lock (FontLock)
        {
            if (_fontResolverInitialized)
            {
                return;
            }

            GlobalFontSettings.FontResolver ??= new WindowsSystemFontResolver();
            _fontResolverInitialized = true;
        }
    }

    private sealed class WindowsSystemFontResolver : IFontResolver
    {
        private static readonly Lazy<byte[]> CachedFontBytes = new(() =>
        {
            var fontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            string[] candidates = ["arial.ttf", "segoeui.ttf", "calibri.ttf", "tahoma.ttf"];
            foreach (var name in candidates)
            {
                var path = Path.Combine(fontsDir, name);
                if (File.Exists(path))
                {
                    return File.ReadAllBytes(path);
                }
            }

            var anyTtf = Directory.EnumerateFiles(fontsDir, "*.ttf").FirstOrDefault();
            return anyTtf is not null ? File.ReadAllBytes(anyTtf) : [];
        });

        public byte[]? GetFont(string faceName) => CachedFontBytes.Value;

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
            new("TotoolOcrSans");
    }
}
