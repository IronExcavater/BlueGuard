// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.InteropServices;

namespace BlueGuard.Views;

// Close keeps its hover colour if the pointer goes straight from it onto a control in the title bar:
// the caption buttons only hear that the pointer left them when it next moves over drag area, which
// the window's InputNonClientPointerSource child reports. Posting it such a move clears the hover.
internal static partial class NonClient
{
    private const uint WmNcMouseMove = 0x00A0;
    private const nint HtCaption = 2;

    public static void ClearCaptionHover(nint hwnd)
    {
        var source = FindWindowEx(hwnd, 0, "InputNonClientPointerSource", null);
        if (source == 0 || !GetWindowRect(source, out var r)) return;
        // Any point on the caption will do; the middle of the title bar is drag area.
        int x = (r.Left + r.Right) / 2, y = (r.Top + r.Bottom) / 2;
        PostMessage(source, WmNcMouseMove, HtCaption, (y << 16) | (x & 0xFFFF));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string className, string? title);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hwnd, out Rect rect);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
}
