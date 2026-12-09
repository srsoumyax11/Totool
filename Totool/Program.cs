using System;
using System.Collections.Generic;
using System.Windows;

namespace Totool;

public class Program
{
    [MTAThread]
    public static void Main(string[] args)
    {
        if (Array.Exists(args, a => a.Equals("--com-server", StringComparison.OrdinalIgnoreCase)
            || a.Equals("-Embedding", StringComparison.OrdinalIgnoreCase)))
        {
            Environment.ExitCode = ComServerHost.Run();
            return;
        }

        if (TryParseToolArgs(args, out var toolId, out var inputPaths))
        {
            Environment.ExitCode = UI.ToolDialogLauncher.Run(toolId, inputPaths);
            return;
        }

        Environment.ExitCode = UI.ToolDialogLauncher.RunManagement();
    }

    private static bool TryParseToolArgs(string[] args, out string toolId, out List<string> inputPaths)
    {
        toolId = string.Empty;
        inputPaths = [];

        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--tool", StringComparison.OrdinalIgnoreCase))
            {
                toolId = args[i + 1];
            }
            else if (args[i].Equals("--input", StringComparison.OrdinalIgnoreCase))
            {
                inputPaths.Add(args[i + 1]);
            }
            else if (args[i].Equals("--input-file", StringComparison.OrdinalIgnoreCase))
            {
                var listPath = args[i + 1];
                if (System.IO.File.Exists(listPath))
                {
                    foreach (var line in System.IO.File.ReadAllLines(listPath))
                    {
                        if (!string.IsNullOrWhiteSpace(line))
                        {
                            inputPaths.Add(line.Trim());
                        }
                    }
                    try { System.IO.File.Delete(listPath); } catch { /* best-effort cleanup */ }
                }
            }
        }

        return !string.IsNullOrWhiteSpace(toolId) && inputPaths.Count > 0;
    }
}
