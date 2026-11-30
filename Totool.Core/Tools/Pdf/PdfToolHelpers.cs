using System;
using System.IO;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Totool.Core.Tools.Pdf;

internal static class PdfToolHelpers
{
    public static double ResolveMarginPoints(string choice) =>
        choice switch
        {
            "Small (20 pt)" => 20.0,
            "Medium (40 pt)" => 40.0,
            _ => 0.0,
        };

    public static void AddImagePage(
        PdfDocument document,
        byte[] encodedImageBytes,
        int pixelWidth,
        int pixelHeight,
        string pageSizeChoice,
        double marginPt,
        (double WidthPt, double HeightPt)? matchPageSize = null)
    {
        var page = document.AddPage();
        ConfigureImagePageSize(page, pageSizeChoice, pixelWidth, pixelHeight, marginPt, matchPageSize);

        using var gfx = XGraphics.FromPdfPage(page);
        using var imageStream = new MemoryStream(encodedImageBytes, 0, encodedImageBytes.Length, writable: false, publiclyVisible: true);
        using var xImg = XImage.FromStream(imageStream);

        var availW = Math.Max(1, page.Width.Point - marginPt * 2);
        var availH = Math.Max(1, page.Height.Point - marginPt * 2);

        var scale = Math.Min(availW / pixelWidth, availH / pixelHeight);
        var drawW = pixelWidth * scale;
        var drawH = pixelHeight * scale;
        var x = (page.Width.Point - drawW) / 2.0;
        var y = (page.Height.Point - drawH) / 2.0;

        gfx.DrawImage(xImg, x, y, drawW, drawH);
    }

    public static (double WidthPt, double HeightPt) GetEffectivePageSizePoints(PdfPage page)
    {
        var swap = Math.Abs(page.Rotate) % 180 != 0;
        return swap
            ? (page.Height.Point, page.Width.Point)
            : (page.Width.Point, page.Height.Point);
    }

    private static void ConfigureImagePageSize(
        PdfPage page,
        string choice,
        int imgW,
        int imgH,
        double marginPt,
        (double WidthPt, double HeightPt)? matchPageSize)
    {
        if (choice.StartsWith("Match First PDF", StringComparison.OrdinalIgnoreCase) && matchPageSize is { } matched)
        {
            var isLandscapeImg = imgW > imgH;
            var lo = Math.Min(matched.WidthPt, matched.HeightPt);
            var hi = Math.Max(matched.WidthPt, matched.HeightPt);
            page.Width = XUnit.FromPoint(isLandscapeImg ? hi : lo);
            page.Height = XUnit.FromPoint(isLandscapeImg ? lo : hi);
            return;
        }

        switch (choice)
        {
            case "A4 Portrait":
                page.Size = PageSize.A4;
                page.Orientation = PageOrientation.Portrait;
                break;
            case "A4 Landscape":
                page.Size = PageSize.A4;
                page.Orientation = PageOrientation.Landscape;
                break;
            case "Letter Portrait":
                page.Size = PageSize.Letter;
                page.Orientation = PageOrientation.Portrait;
                break;
            default:
                page.Width = XUnit.FromPoint(imgW * 0.75 + marginPt * 2);
                page.Height = XUnit.FromPoint(imgH * 0.75 + marginPt * 2);
                break;
        }
    }
    public static PdfDocument OpenDocument(string path, PdfDocumentOpenMode mode)
    {
        try
        {
            return PdfReader.Open(path, mode);
        }
        catch (PdfReaderException ex)
        {
            throw new InvalidOperationException(
                "This PDF is password-protected or corrupted. Use \"Remove Password\" first if it is encrypted.",
                ex);
        }
    }

    public static PdfDocument OpenDocument(Stream stream, PdfDocumentOpenMode mode)
    {
        try
        {
            return PdfReader.Open(stream, mode);
        }
        catch (PdfReaderException ex)
        {
            throw new InvalidOperationException(
                "This PDF is password-protected or corrupted. Use \"Remove Password\" first if it is encrypted.",
                ex);
        }
    }
}
