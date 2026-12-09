using System;
using System.Runtime.InteropServices;
using System.Threading;
using Totool.ShellExtension;

namespace Totool;

internal static class ComServerHost
{
    private const uint ClsctxLocalServer = 0x4;
    private const uint RegclsMultipleUse = 0x1;
    private const uint RegclsSuspended = 0x4;
    private const int IdleTimeoutMs = 120_000;

    private static readonly Guid ExplorerCommandClsid = new("7F4D8C10-2B3A-4E91-9A11-5E8C01A4B201");
    private static readonly Guid IUnknownIid = new("00000000-0000-0000-C000-000000000046");

    public static int Run()
    {
        var exitCode = 0;
        var staThread = new Thread(() =>
        {
            var clsid = ExplorerCommandClsid;
            var factory = new ExplorerCommandFactory();
            var hr = CoRegisterClassObject(
                ref clsid,
                factory,
                ClsctxLocalServer,
                RegclsMultipleUse | RegclsSuspended,
                out var cookie);

            if (hr != 0)
            {
                Totool.Core.Diagnostics.ErrorLogStore.Log("Shell.ComServer", $"CoRegisterClassObject failed: 0x{hr:X8}");
                exitCode = 1;
                return;
            }

            try
            {
                _ = CoResumeClassObjects();

                var mainThreadId = GetCurrentThreadId();
                using var idleTimer = new Timer(_ =>
                {
                    if (Environment.TickCount64 - factory.LastActivityTicks >= IdleTimeoutMs)
                    {
                        PostThreadMessage(mainThreadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
                    }
                }, null, IdleTimeoutMs, 5_000);

                while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
                {
                    TranslateMessage(ref msg);
                    DispatchMessage(ref msg);
                }
            }
            finally
            {
                _ = CoRevokeClassObject(cookie);
            }
        });

        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        staThread.Join();
        return exitCode;
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("00000001-0000-0000-C000-000000000046")]
    private interface IClassFactory
    {
        [PreserveSig]
        int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject);

        [PreserveSig]
        int LockServer([MarshalAs(UnmanagedType.Bool)] bool fLock);
    }

    private sealed class ExplorerCommandFactory : IClassFactory
    {
        private long _lastActivityTicks = Environment.TickCount64;

        public long LastActivityTicks => Volatile.Read(ref _lastActivityTicks);

        public int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject)
        {
            Volatile.Write(ref _lastActivityTicks, Environment.TickCount64);
            ppvObject = IntPtr.Zero;

            if (pUnkOuter != IntPtr.Zero)
            {
                return unchecked((int)0x80040110); // CLASS_E_NOAGGREGATION
            }

            var instance = new TotoolExplorerCommand();
            var unk = Marshal.GetIUnknownForObject(instance);
            try
            {
                var iid = riid == Guid.Empty ? IUnknownIid : riid;
                return Marshal.QueryInterface(unk, in iid, out ppvObject);
            }
            finally
            {
                Marshal.Release(unk);
            }
        }

        public int LockServer(bool fLock)
        {
            Volatile.Write(ref _lastActivityTicks, Environment.TickCount64);
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("ole32.dll")]
    private static extern int CoRegisterClassObject(
        ref Guid rclsid,
        [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
        uint dwClsContext,
        uint flags,
        out uint lpdwRegister);

    [DllImport("ole32.dll")]
    private static extern int CoResumeClassObjects();

    [DllImport("ole32.dll")]
    private static extern int CoRevokeClassObject(uint dwRegister);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);
}
