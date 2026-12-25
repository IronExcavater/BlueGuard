// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.InteropServices;

namespace BlueGuard.Tray;

// H.NotifyIcon's old menu windows outlive a rebuild: it calls Window.Close on them, but they stay,
// hidden, one more each time. They're found here (this thread's hidden WinUI windows, bar the host)
// and closed after the new one exists.
internal static unsafe partial class MenuWindows
{
    private const uint WmClose = 0x0010, WmWindowPosChanging = 0x0046, SwpHideWindow = 0x0080;
    private static readonly List<nint> Found = [];
    private static Func<bool>? _holdHide;

    // H.NotifyIcon hides a menu window straight after hiding its menu, which would cut a fade off.
    // While hold() is true that hide is dropped; the menu's own Closed handler hides the window again
    // once it really closes.
    public static void HoldHides(nint hwnd, Func<bool> hold)
    {
        _holdHide = hold;
        SetWindowSubclass(hwnd, &OnMenuMessage, 2, 0); // a second call for the same window just replaces it
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static nint OnMenuMessage(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == WmWindowPosChanging && (((WindowPos*)lParam)->Flags & SwpHideWindow) != 0 && _holdHide?.Invoke() == true)
            ((WindowPos*)lParam)->Flags &= ~SwpHideWindow;
        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public nint Hwnd, InsertAfter;
        public int X, Y, Width, Height;
        public uint Flags;
    }

    // The front-most menu of this app; the enumeration goes front to back.
    public static nint FrontMenu()
    {
        nint front = 0;
        EnumThreadWindows(GetCurrentThreadId(), &IsMenu, (nint)(&front));
        return front;
    }

    public static void BringToFront(nint menu)
    {
        const uint noSizeMoveActivate = 0x0013;
        if (IsWindowVisible(menu)) SetWindowPos(menu, 0, 0, 0, 0, 0, noSizeMoveActivate);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int IsMenu(nint hwnd, nint front)
    {
        if (!IsWindowVisible(hwnd) || ClassOf(hwnd) != "Microsoft.UI.Content.PopupWindowSiteBridge") return 1;
        *(nint*)front = hwnd;
        return 0;
    }

    private static string ClassOf(nint hwnd)
    {
        var name = stackalloc char[64];
        return new string(name, 0, GetClassName(hwnd, name, 64));
    }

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
        if (!IsWindowVisible(hwnd) && ClassOf(hwnd) == "WinUIDesktopWin32WindowClass") Found.Add(hwnd);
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

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowSubclass(nint hwnd, delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);

    [LibraryImport("comctl32.dll")]
    private static partial nint DefSubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);
}
