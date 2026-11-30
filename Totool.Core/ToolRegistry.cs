using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Totool.Core.Abstractions;
using Totool.Core.Tools.Archive;
using Totool.Core.Tools.Files;
using Totool.Core.Tools.Image;
using Totool.Core.Tools.Pdf;
using Totool.Core.Tools.Text;

namespace Totool.Core;

/// <summary>
/// Central registry of all available tools, grouped by category and matched by file extension.
/// Add new <see cref="ITool"/> implementations here to automatically surface them everywhere.
/// </summary>
public sealed class ToolRegistry
{
    private readonly List<ITool> _tools;
    private readonly Dictionary<string, ITool> _byId;

    public static ToolRegistry Default { get; } = new(
    [
        new ImageCompressTool(),
        new ImageResizeTool(),
        new ImageConvertTool(),
        new ImageToPdfTool(),
        new ImageToIcoTool(),
        new ImageTransformTool(),
        new ImageStripMetadataTool(),
        new PdfCompressTool(),
        new PdfMergeTool(),
        new PdfSplitTool(),
        new PdfSplitAllTool(),
        new PdfRotateTool(),
        new PdfReverseTool(),
        new PdfStripMetadataTool(),
        new PdfProtectTool(),
        new PdfUnlockTool(),
        new ZipExtractTool(),
        new JsonFormatTool(),
        new OcrExtractTool(),
        new FileChecksumTool(),
    ]);

    public ToolRegistry(IEnumerable<ITool> tools)
    {
        _tools = tools.ToList();
        _byId = _tools.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<ITool> AllTools => _tools;

    public ITool? GetById(string id) =>
        _byId.TryGetValue(id, out var tool) ? tool : null;

    public IReadOnlyList<ITool> GetToolsForFile(string filePath)
    {
        var ext = Path.GetExtension(filePath);
        return _tools
            .Where(t => MatchesExtension(t, ext))
            .ToList();
    }

    public static bool IsDecodeOnlyImageExtension(string? extension) =>
        ImageToolHelpers.IsDecodeOnlyExtension(extension);

    public static bool MatchesExtension(ITool tool, string? extension)
    {
        if (tool.SupportedExtensions.Contains("*", StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(extension)
            && tool.SupportedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyDictionary<string, IReadOnlyList<ITool>> GetGroupedToolsForFile(string filePath)
    {
        return GetToolsForFile(filePath)
            .GroupBy(t => t.Category, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ITool>)g.ToList(), StringComparer.OrdinalIgnoreCase);
    }
}
