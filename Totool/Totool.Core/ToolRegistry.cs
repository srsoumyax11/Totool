using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Totool.Core.Abstractions;
using Totool.Core.Tools.Archive;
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
        new PdfSplitTool(),
        new PdfRotateTool(),
        new PdfReverseTool(),
        new PdfStripMetadataTool(),
        new ZipExtractTool(),
        new JsonFormatTool(),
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
        if (string.IsNullOrWhiteSpace(ext))
        {
            return [];
        }

        return _tools
            .Where(t => t.SupportedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            .ToList();
    }

    public IReadOnlyDictionary<string, IReadOnlyList<ITool>> GetGroupedToolsForFile(string filePath)
    {
        return GetToolsForFile(filePath)
            .GroupBy(t => t.Category, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ITool>)g.ToList(), StringComparer.OrdinalIgnoreCase);
    }
}
