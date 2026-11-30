using System;
using System.IO;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Totool.Core.Tools.Pdf;

internal static class PdfToolHelpers
{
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
