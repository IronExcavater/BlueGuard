// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BlueGuard.Views;

[StructLayout(LayoutKind.Sequential)]
internal struct WindowRect
{
    public int Left, Top, Right, Bottom;
}

// The settings window while the user drags it or its edges. Windows asks for each new size before using it,
// so the window can follow its content as it's dragged; AppWindow only tells afterwards.
internal static unsafe partial class WindowDrag
{
    private const uint WmSizing = 0x0214, WmEnterSizeMove = 0x0231, WmExitSizeMove = 0x0232;

    private static SettingsWindow? _window;

    public static void Attach(SettingsWindow window, nint hwnd)
    {
        _window = window; // there's only ever one
        SetWindowSubclass(hwnd, &OnMessage, 1, 0);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint OnMessage(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        switch (msg)
        {
            case WmEnterSizeMove:
                _window?.OnDragStarted();
                break;
            case WmSizing:
                _window?.OnDragging((int)wParam, ref *(WindowRect*)lParam);
                return 1;
            case WmExitSizeMove:
                _window?.OnDragEnded();
                break;
        }
        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowSubclass(nint hwnd, delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);

    [LibraryImport("comctl32.dll")]
    private static partial nint DefSubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);
}
