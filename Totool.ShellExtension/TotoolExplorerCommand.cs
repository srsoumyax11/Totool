using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Totool.Core;
using Totool.Core.Abstractions;

namespace Totool.ShellExtension;

internal static class ShellHResult
{
    public const int S_OK = 0;
    public const int S_FALSE = 1;
    public const int E_NOTIMPL = unchecked((int)0x80004001);
}

/// <summary>
/// Root Windows 11 Explorer context-menu command.
/// Adapts its title to the selected file category (e.g. "Totool • Image", "Totool • PDF")
/// and exposes matching actions as a 1-level submenu (e.g. "Compress") so Windows 11's
/// modern context menu renders every item reliably.
/// </summary>
[ComVisible(true)]
[Guid("7F4D8C10-2B3A-4E91-9A11-5E8C01A4B201")]
public sealed class TotoolExplorerCommand : IExplorerCommand
{
    private static readonly Guid CommandGuid = new("7F4D8C10-2B3A-4E91-9A11-5E8C01A4B201");
    private static readonly object SelectionCacheLock = new();
    private static IntPtr _cachedArrayPtr;
    private static uint _cachedArrayCount;
    private static long _cachedTimestampTicks;
    private static IReadOnlyList<string> _cachedPaths = [];

    public int GetTitle(IShellItemArray? psiItemArray, out string? ppszName)
    {
        var paths = TryGetSelectedFilePaths(psiItemArray);
        if (paths.Count > 0)
        {
            var specificCategories = ToolRegistry.Default.AllTools
                .Where(t => IsToolVisibleForSelection(t, paths))
                .Select(t => t.Category)
                .Where(c => !string.Equals(c, "File", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (specificCategories.Count == 1)
            {
                ppszName = $"Totool • {specificCategories[0]}";
                return ShellHResult.S_OK;
            }
        }

        ppszName = "Totool";
        return ShellHResult.S_OK;
    }

    public int GetIcon(IShellItemArray? psiItemArray, out string? ppszIcon)
    {
        var dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppContext.BaseDirectory;
        var icoPath = Path.Combine(dir, "Assets", "Totool.ico");
        if (File.Exists(icoPath))
        {
            ppszIcon = icoPath;
            return ShellHResult.S_OK;
        }

        var exePath = GetHostExePath();
        ppszIcon = File.Exists(exePath) ? $"{exePath},0" : null;
        return ppszIcon is not null ? ShellHResult.S_OK : ShellHResult.E_NOTIMPL;
    }

    public int GetToolTip(IShellItemArray? psiItemArray, out string? ppszInfotip)
    {
        ppszInfotip = "File tools for this item";
        return ShellHResult.S_OK;
    }

    public int GetCanonicalName(out Guid pguidCommandName)
    {
        pguidCommandName = CommandGuid;
        return ShellHResult.S_OK;
    }

    public int GetState(IShellItemArray? psiItemArray, bool fOkToBeSlow, out EXPCMDSTATE pCmdState)
    {
        var paths = TryGetSelectedFilePaths(psiItemArray);
        if (paths.Count == 0)
        {
            pCmdState = EXPCMDSTATE.ECS_HIDDEN;
            return ShellHResult.S_OK;
        }

        var settings = TotoolSettings.LoadCached();
        var anyTool = ToolRegistry.Default.AllTools.Any(t =>
            settings.IsToolEnabled(t.Id)
            && IsToolVisibleForSelection(t, paths));

        pCmdState = anyTool ? EXPCMDSTATE.ECS_ENABLED : EXPCMDSTATE.ECS_HIDDEN;
        return ShellHResult.S_OK;
    }

    internal static bool IsToolVisibleForSelection(ITool tool, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return false;
        }

        if (paths.Count > 1 && tool is not IBatchTool)
        {
            return false;
        }

        if (tool is IBatchTool batchTool)
        {
            if (paths.Count < 2 && batchTool.RequiresMultipleFiles)
            {
                return false;
            }

            if (!batchTool.SupportsSelection(paths))
            {
                return false;
            }
        }

        return paths.All(p => ToolRegistry.MatchesExtension(tool, Path.GetExtension(p)));
    }

    public int Invoke(IShellItemArray? psiItemArray, IntPtr pbc) => ShellHResult.S_OK;

    public int GetFlags(out EXPCMDFLAGS pFlags)
    {
        pFlags = EXPCMDFLAGS.ECF_HASSUBCOMMANDS;
        return ShellHResult.S_OK;
    }

    public int EnumSubCommands(out IEnumExplorerCommand? ppEnum)
    {
        var commands = ToolRegistry.Default.AllTools
            .Select(t => (IExplorerCommand)new ToolActionExplorerCommand(t))
            .ToArray();

        ppEnum = new EnumExplorerCommand(commands);
        return ShellHResult.S_OK;
    }

    internal static string? TryGetFirstFilePath(IShellItemArray? items)
    {
        var paths = TryGetSelectedFilePaths(items);
        return paths.Count > 0 ? paths[0] : null;
    }

    internal static IReadOnlyList<string> TryGetSelectedFilePaths(IShellItemArray? items)
    {
        if (items is null)
        {
            return [];
        }

        items.GetCount(out var count);
        if (count == 0)
        {
            return [];
        }

        var ptr = Marshal.GetIUnknownForObject(items);
        try
        {
            var nowTicks = Environment.TickCount64;
            lock (SelectionCacheLock)
            {
                if (_cachedArrayPtr == ptr
                    && _cachedArrayCount == count
                    && (nowTicks - _cachedTimestampTicks) < 250)
                {
                    return _cachedPaths;
                }
            }

            var list = new List<string>((int)Math.Min(count, 100));
            for (uint i = 0; i < count; i++)
            {
                items.GetItemAt(i, out var item);
                if (item is null)
                {
                    continue;
                }

                try
                {
                    if (item.GetDisplayName(SIGDN.SIGDN_FILESYSPATH, out var path) == ShellHResult.S_OK
                        && !string.IsNullOrWhiteSpace(path)
                        && File.Exists(path))
                    {
                        list.Add(path);
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(item);
                }
            }

            var result = list.AsReadOnly();
            lock (SelectionCacheLock)
            {
                _cachedArrayPtr = ptr;
                _cachedArrayCount = count;
                _cachedTimestampTicks = Environment.TickCount64;
                _cachedPaths = result;
            }

            return result;
        }
        finally
        {
            Marshal.Release(ptr);
        }
    }

    internal static string GetHostExePath()
    {
        var dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppContext.BaseDirectory;
        return Path.Combine(dir, "Totool.exe");
    }

    internal static Guid CreateDeterministicGuid(string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"Totool.ShellExtension:{key}"));
        return new Guid(hash.AsSpan(0, 16));
    }
}

internal sealed class ToolActionExplorerCommand(ITool tool) : IExplorerCommand
{
    private readonly Guid _canonicalGuid = TotoolExplorerCommand.CreateDeterministicGuid(tool.Id);

    public int GetTitle(IShellItemArray? psiItemArray, out string? ppszName)
    {
        ppszName = tool.Name;
        return ShellHResult.S_OK;
    }

    public int GetIcon(IShellItemArray? psiItemArray, out string? ppszIcon)
    {
        ppszIcon = null;
        return ShellHResult.E_NOTIMPL;
    }

    public int GetToolTip(IShellItemArray? psiItemArray, out string? ppszInfotip)
    {
        ppszInfotip = tool.Description;
        return ShellHResult.S_OK;
    }

    public int GetCanonicalName(out Guid pguidCommandName)
    {
        pguidCommandName = _canonicalGuid;
        return ShellHResult.S_OK;
    }

    public int GetState(IShellItemArray? psiItemArray, bool fOkToBeSlow, out EXPCMDSTATE pCmdState)
    {
        if (!TotoolSettings.LoadCached().IsToolEnabled(tool.Id))
        {
            pCmdState = EXPCMDSTATE.ECS_HIDDEN;
            return ShellHResult.S_OK;
        }

        var paths = TotoolExplorerCommand.TryGetSelectedFilePaths(psiItemArray);
        pCmdState = TotoolExplorerCommand.IsToolVisibleForSelection(tool, paths)
            ? EXPCMDSTATE.ECS_ENABLED
            : EXPCMDSTATE.ECS_HIDDEN;
        return ShellHResult.S_OK;
    }

    public int Invoke(IShellItemArray? psiItemArray, IntPtr pbc)
    {
        var paths = TotoolExplorerCommand.TryGetSelectedFilePaths(psiItemArray);
        if (paths.Count == 0)
        {
            return ShellHResult.S_OK;
        }

        try
        {
            var exePath = TotoolExplorerCommand.GetHostExePath();
            var inputArgs = string.Join(" ", paths.Select(p => $"--input \"{p}\""));
            var fullArgs = $"--tool {tool.Id} {inputArgs}";
            if (paths.Count > 20 || fullArgs.Length > 2000)
            {
                var batchDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Totool");
                Directory.CreateDirectory(batchDir);
                var batchFile = Path.Combine(batchDir, $"batch_{Guid.NewGuid():N}.txt");
                File.WriteAllLines(batchFile, paths, Encoding.UTF8);
                fullArgs = $"--tool {tool.Id} --input-file \"{batchFile}\"";
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = fullArgs,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            Totool.Core.Diagnostics.ErrorLogStore.Log("Shell.Invoke", ex.Message, tool.Id, Path.GetExtension(paths[0]), ex);
        }

        return ShellHResult.S_OK;
    }

    public int GetFlags(out EXPCMDFLAGS pFlags)
    {
        pFlags = EXPCMDFLAGS.ECF_DEFAULT;
        return ShellHResult.S_OK;
    }

    public int EnumSubCommands(out IEnumExplorerCommand? ppEnum)
    {
        ppEnum = null;
        return ShellHResult.E_NOTIMPL;
    }
}

internal sealed class EnumExplorerCommand(IExplorerCommand[] commands) : IEnumExplorerCommand
{
    private int _index;

    public int Next(uint celt, IExplorerCommand[] pUICommand, out uint pceltFetched)
    {
        uint fetched = 0;
        while (fetched < celt && _index < commands.Length)
        {
            pUICommand[fetched] = commands[_index];
            fetched++;
            _index++;
        }

        pceltFetched = fetched;
        return fetched == celt ? ShellHResult.S_OK : ShellHResult.S_FALSE;
    }

    public int Skip(uint celt)
    {
        _index = Math.Min(commands.Length, _index + (int)celt);
        return ShellHResult.S_OK;
    }

    public int Reset()
    {
        _index = 0;
        return ShellHResult.S_OK;
    }

    public int Clone(out IEnumExplorerCommand ppenum)
    {
        ppenum = new EnumExplorerCommand(commands) { _index = _index };
        return ShellHResult.S_OK;
    }
}
