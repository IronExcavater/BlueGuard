// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BlueGuard.Tray;

// A system-wide shortcut. Windows posts WM_HOTKEY to the window it's registered for, so that window
// is subclassed to catch it.
internal static unsafe partial class GlobalHotkey
{
    // ponytail: fixed shortcut; a picker if anyone needs another.
    public const string Keys = "Ctrl+Alt+B";

    private const int Id = 1;
    private const uint WmHotkey = 0x0312;
    private const uint ModAlt = 0x1, ModControl = 0x2, ModNoRepeat = 0x4000;
    private const uint VkB = 0x42;

    private static nint _hwnd;
    private static Action? _pressed;

    // False when another app already holds the shortcut.
    public static bool Register(nint hwnd, Action pressed)
    {
        if (_hwnd == 0) SetWindowSubclass(hwnd, &OnMessage, 1, 0);
        _hwnd = hwnd;
        _pressed = pressed;
        UnregisterHotKey(hwnd, Id);
        return RegisterHotKey(hwnd, Id, ModControl | ModAlt | ModNoRepeat, VkB);
    }

    public static void Unregister()
    {
        if (_hwnd != 0) UnregisterHotKey(_hwnd, Id);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint OnMessage(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == WmHotkey && wParam == Id) _pressed?.Invoke();
        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hwnd, int id);

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowSubclass(nint hwnd, delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);

    [LibraryImport("comctl32.dll")]
    private static partial nint DefSubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);
}
