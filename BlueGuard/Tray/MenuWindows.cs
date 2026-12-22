// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.InteropServices;

namespace BlueGuard.Tray;

// H.NotifyIcon's old menu windows outlive a rebuild: it calls Window.Close on them, but they stay,
// hidden, one more each time. They're found here (this thread's hidden WinUI windows, bar the host)
// and closed after the new one exists.
internal static unsafe partial class MenuWindows
{
    private const uint WmClose = 0x0010;
    private static readonly List<nint> Found = [];

    public static List<nint> FindHidden(nint except)
    {
        Found.Clear();
        EnumThreadWindows(GetCurrentThreadId(), &Collect, 0);
        Found.Remove(except);
        return [.. Found];
    }

    public static void Close(IEnumerable<nint> windows)
    {
        foreach (var hwnd in windows) PostMessage(hwnd, WmClose, 0, 0);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int Collect(nint hwnd, nint data)
    {
        var name = stackalloc char[64];
        var length = GetClassName(hwnd, name, 64);
        if (!IsWindowVisible(hwnd) && new string(name, 0, length) == "WinUIDesktopWin32WindowClass") Found.Add(hwnd);
        return 1;
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumThreadWindows(uint thread, delegate* unmanaged[Stdcall]<nint, nint, int> callback, nint data);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static partial int GetClassName(nint hwnd, char* name, int size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
}
