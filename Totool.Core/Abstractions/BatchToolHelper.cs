using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Totool.Core.Abstractions;

internal static class BatchToolHelper
{
    public static async Task<ToolExecutionResult> RunPerFileBatchAsync(
        ITool tool,
        IReadOnlyList<string> inputPaths,
        string outputFolder,
        IReadOnlyDictionary<string, object?> options,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        if (inputPaths.Count == 0)
        {
            return ToolExecutionResult.Fail("No input files selected.");
        }

        var overwrite = ToolOptionHelper.GetBool(options, "__overwrite", false);
        long totalOrig = 0;
        long totalOut = 0;
        string? lastOut = null;
        var processedCount = 0;

        for (var i = 0; i < inputPaths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = inputPaths[i];
            if (!File.Exists(input))
            {
                continue;
            }

            string targetPath;
            if (overwrite)
            {
                targetPath = input;
            }
            else
            {
                var defaultName = Path.GetFileName(tool.GetDefaultOutputPath(input, options));
                targetPath = OutputPathHelper.GetUniqueFilePath(Path.Combine(outputFolder, defaultName));
            }

            var res = await tool.ExecuteAsync(input, targetPath, options, null, cancellationToken).ConfigureAwait(false);
            if (!res.Success)
            {
                return res;
            }

            totalOrig += res.OriginalBytes;
            totalOut += res.OutputBytes;
            lastOut = res.OutputPath;
            processedCount++;
            progress?.Report((i + 1) / (double)inputPaths.Count);
        }

        if (processedCount == 0)
        {
            return ToolExecutionResult.Fail("None of the selected input files were found.");
        }

        return ToolExecutionResult.Ok(lastOut ?? outputFolder, totalOrig, totalOut);
    }
}
