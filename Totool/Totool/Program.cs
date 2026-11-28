using System;
using System.Collections.Generic;
using System.Windows;

namespace Totool;

public class Program
{
    [MTAThread]
    public static void Main(string[] args)
    {
        if (TryParseToolArgs(args, out var toolId, out var inputPaths))
        {
            Environment.ExitCode = UI.ToolDialogLauncher.Run(toolId, inputPaths);
            return;
        }

        MessageBox.Show(
            "Totool runs from the Windows 11 File Explorer right-click menu.\n\nRight-click any image, PDF, ZIP, or JSON file to use Totool.",
            "Totool",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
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
        }

        return !string.IsNullOrWhiteSpace(toolId) && inputPaths.Count > 0;
    }
}
