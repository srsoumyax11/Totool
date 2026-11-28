using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Totool.Core;

namespace Totool.UI;

internal static class ToolDialogLauncher
{
    public static int Run(string toolId, IReadOnlyList<string> inputPaths)
    {
        var tool = ToolRegistry.Default.GetById(toolId);
        var validPaths = inputPaths.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)).ToList();
        if (tool is null || validPaths.Count == 0)
        {
            return 1;
        }

        var exitCode = 0;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new Application
                {
                    ShutdownMode = ShutdownMode.OnMainWindowClose,
                };
#pragma warning disable WPF0001
                app.ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001

                var window = new ToolDialogWindow(tool, validPaths);
                app.Run(window);
            }
            catch
            {
                exitCode = 1;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return exitCode;
    }
}
