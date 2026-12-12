# Totool Application Audit

**Review date:** 2026-12-12  
**Reviewed revision:** `c5e9f8b` (`main`)  
**Scope:** UI/accessibility, security, performance, and memory behavior in the WPF application, Windows Explorer integration, and file-processing tools.

## Executive summary

The source shows several good safeguards, including ZIP path traversal checks, secure XML parser settings for SVG, cancellation support in long-running operations, and offline-by-default file processing. The main risks identified are unbounded resource consumption when extracting ZIP archives or decoding large images, repeated full-document work in PDF target-size compression, and limited accessibility labels on reorder controls.

| Area | Result |
| --- | --- |
| UI | One low-priority accessibility improvement identified; runtime accessibility and display testing remain outstanding. |
| Security | One medium-priority local availability risk identified in ZIP extraction. No remote attack path was established by this static review. |
| Performance | PDF target-size compression may repeat full-document work; large batch thumbnail generation is unbounded. |
| Memory | Large image and PDF inputs can require multiple full-size in-memory representations without explicit application-level limits. |

Severity describes likely user impact in the context of this desktop application. It is not a statement that an issue has been exploited.

## Findings

### UI-01 — Reorder buttons need descriptive accessible names

**Severity: Low**  
**Evidence:** [`ToolDialogWindow.cs`](../Totool/UI/ToolDialogWindow.cs#L1868-L1903)

The file-order controls use the visible glyphs `↑`, `↓`, and `×`, without explicit UI Automation names. These labels may not clearly communicate the action and affected file to screen-reader users.

**Recommendation:** Set explicit automation names such as “Move [file name] up”, “Move [file name] down”, and “Remove [file name]”. Verify keyboard navigation, focus visibility, screen-reader announcements, high contrast, and display scaling on Windows.

**Positive UI controls:** The tool dialog supports scrolling on smaller work areas, provides progress feedback, and allows cancellation. Those behaviors were reviewed in source; they were not exercised in a Windows UI session.

### SEC-01 — ZIP extraction has no application-level output limits

**Severity: Medium (local availability)**  
**Evidence:** [`ZipExtractTool.cs`](../Totool.Core/Tools/Archive/ZipExtractTool.cs#L58-L94)

Extraction checks destination paths to prevent ZIP path traversal, but extracts each entry without limits on the number of entries or total uncompressed bytes. A user who processes an unusually large or highly compressed archive could consume substantial disk space and processing time. Cancellation is checked between entries, not while `ExtractToFile` is writing an entry.

**Recommendation:** Preflight entry count and declared expanded size against documented limits, enforce a cumulative byte budget while extracting, and remove partial output when an operation is cancelled or exceeds a limit. Keep the existing destination-path validation.

**Positive security controls:** SVG parsing prohibits DTD processing and disables external XML resolution ([`SvgRasterizer.cs`](../Totool.Core/Tools/Image/SvgRasterizer.cs#L52-L69)). The README describes local file processing and the optional, user-triggered update check; no automatic file-upload path was identified in the reviewed source.

### PERF-01 — PDF target-size mode may recompress the complete document repeatedly

**Severity: Medium for large PDFs**  
**Evidence:** [`PdfCompressTool.cs`](../Totool.Core/Tools/Pdf/PdfCompressTool.cs#L149-L164), [`PdfCompressTool.cs`](../Totool.Core/Tools/Pdf/PdfCompressTool.cs#L250-L318), [`PdfCompressTool.cs`](../Totool.Core/Tools/Pdf/PdfCompressTool.cs#L324-L342)

Target-size compression loads the full input into a byte array and performs a quality search followed, when needed, by downscaling passes. Each pass reopens and processes the PDF and produces another in-memory output buffer. The amount of work therefore increases with document size and the number of image streams.

**Recommendation:** Profile representative large PDFs on Windows, report progress at pass/page granularity, and consider avoiding redundant passes or using bounded temporary-file/stream-based intermediates where supported.

### PERF-02 — Batch thumbnails are scheduled and retained without a bound

**Severity: Low to Medium for very large selections**  
**Evidence:** [`ToolDialogWindow.cs`](../Totool/UI/ToolDialogWindow.cs#L1831-L1844), [`TotoolExplorerCommand.cs`](../Totool.ShellExtension/TotoolExplorerCommand.cs#L185-L218)

The reorder list starts a separate background thumbnail task for each uncached selected path and retains successful thumbnails for the dialog lifetime. Explorer selection processing also iterates the full selection. Very large multi-file selections can create unnecessary concurrent work and delay dialog responsiveness.

**Recommendation:** Load thumbnails lazily or through a bounded queue, avoid retaining thumbnails for rows that are no longer visible, and consider a sensible selection limit or a clear large-batch warning.

### MEM-01 — Large decoded images can create multiple full-frame buffers

**Severity: Medium for unusually large or malformed image inputs**  
**Evidence:** [`ImageToolHelpers.cs`](../Totool.Core/Tools/Image/ImageToolHelpers.cs#L130-L162), [`ImageToolHelpers.cs`](../Totool.Core/Tools/Image/ImageToolHelpers.cs#L322-L361), [`MagickCodecHelper.cs`](../Totool.Core/Tools/Image/MagickCodecHelper.cs#L140-L171)

Non-SVG image decode paths do not apply an application-level maximum pixel dimension before decoding. Some operations also allocate full-frame pixel arrays or converted bitmap copies. Peak memory can therefore be several times the decoded image size, and a very large input can cause excessive memory use or an out-of-memory failure.

**Recommendation:** Validate dimensions and pixel count before full decode where the codec permits, impose a documented limit or ask for confirmation above it, and reduce avoidable full-frame copies. SVG rasterization already applies a 1024-pixel maximum dimension by default ([`SvgRasterizer.cs`](../Totool.Core/Tools/Image/SvgRasterizer.cs#L15-L49)).

### MEM-02 — PDF compression retains full input and output buffers

**Severity: Medium for large PDFs**  
**Evidence:** [`PdfCompressTool.cs`](../Totool.Core/Tools/Pdf/PdfCompressTool.cs#L149-L164), [`PdfCompressTool.cs`](../Totool.Core/Tools/Pdf/PdfCompressTool.cs#L329-L342)

In target-size mode the original PDF bytes remain available while each compression pass builds a PDF document and an output memory stream, then copies the output into a byte array. Large documents can consequently create high peak memory usage, especially during repeated passes (see PERF-01).

**Recommendation:** Measure peak working set for representative documents. Where practical, stream intermediate results to temporary files, dispose of each pass before starting the next, and define an input-size policy with a user-facing message.

## Review notes and limits

- This was a **static source review** of the revision listed above. It was not a penetration test, formal compliance assessment, or runtime performance benchmark.
- The project targets Windows and its CI workflow runs on `windows-latest`; no Windows UI, accessibility, large-file, or resource-exhaustion tests were run as part of this review.
- Findings describe risks inferred from the reviewed code. No crafted test input was used, and no issue was confirmed through exploitation.
- Recommended follow-up: implement the resource limits and accessible names, then test on Windows with large representative files, keyboard-only navigation, a screen reader, and memory/CPU profiling.