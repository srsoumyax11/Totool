using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Svg;
using Windows.Graphics.Imaging;

namespace Totool.Core.Tools.Image;

internal static class SvgRasterizer
{
    public const int DefaultMaxDimension = 1024;

    public static (int Width, int Height) GetRasterDimensions(string inputPath, int maxDimension = DefaultMaxDimension)
    {
        var doc = OpenSvgDocument(inputPath);
        var size = doc.GetDimensions();
        var rawW = size.Width > 0 ? size.Width : maxDimension;
        var rawH = size.Height > 0 ? size.Height : maxDimension;
        var scale = maxDimension / Math.Max(rawW, rawH);
        return (Math.Max(1, (int)Math.Round(rawW * scale)), Math.Max(1, (int)Math.Round(rawH * scale)));
    }

    public static async Task<SoftwareBitmap> LoadAsSoftwareBitmapAsync(
        string inputPath,
        int maxDimension = DefaultMaxDimension,
        CancellationToken cancellationToken = default)
    {
        var doc = OpenSvgDocument(inputPath);
        var size = doc.GetDimensions();
        var rawW = size.Width > 0 ? size.Width : maxDimension;
        var rawH = size.Height > 0 ? size.Height : maxDimension;
        var scale = maxDimension / Math.Max(rawW, rawH);
        var targetW = Math.Max(1, (int)Math.Round(rawW * scale));
        var targetH = Math.Max(1, (int)Math.Round(rawH * scale));

        using var gdiBitmap = new Bitmap(targetW, targetH);
        using (var graphics = Graphics.FromImage(gdiBitmap))
        {
            graphics.Clear(Color.Transparent);
            doc.Draw(graphics, new SizeF(targetW, targetH));
        }

        using var ms = new MemoryStream();
        gdiBitmap.Save(ms, ImageFormat.Png);
        return await ImageToolHelpers.LoadSoftwareBitmapAsync(ms.ToArray(), cancellationToken).ConfigureAwait(false);
    }

    private static SvgDocument OpenSvgDocument(string inputPath)
    {
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
            };
            using var reader = XmlReader.Create(inputPath, settings);
            var xmlDoc = new XmlDocument { XmlResolver = null };
            xmlDoc.Load(reader);
            return SvgDocument.Open(xmlDoc)
                ?? throw new InvalidOperationException("Could not read this SVG file.");
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException("Could not read this SVG file (it may be invalid or corrupted).", ex);
        }
    }
}
