// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BlueGuard.Tray;

// A system-wide shortcut. Windows posts WM_HOTKEY to the window it's registered for, so that window
// (the hidden host window) is subclassed to catch it. It also hears display changes for the tray.
internal static unsafe partial class GlobalHotkey
{
    // RegisterHotKey's MOD_* flags; the default is Ctrl+Alt+B.
    public const int Alt = 0x1, Control = 0x2, Shift = 0x4;
    public const int DefaultModifiers = Control | Alt, DefaultKey = 0x42;

    private const int Id = 1;
    private const uint WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;

    private const uint WmDisplayChange = 0x007E, WmSettingChange = 0x001A, SpiSetWorkArea = 0x002F;

    private static nint _hwnd;
    private static Action? _pressed;

    // Monitors were added, removed, woke up or changed resolution, or the taskbar moved.
    public static event Action? DisplayChanged;

    public static void Attach(nint hwnd)
    {
        if (_hwnd != 0) return;
        _hwnd = hwnd;
        SetWindowSubclass(hwnd, &OnMessage, 1, 0);
    }

    // False when another app already holds the shortcut.
    // Call Attach first.
    public static bool Register(int modifiers, int key, Action pressed)
    {
        _pressed = pressed;
        UnregisterHotKey(_hwnd, Id);
        return RegisterHotKey(_hwnd, Id, (uint)modifiers | ModNoRepeat, (uint)key);
    }

    // Key names as this keyboard layout prints them ("Strg" on a German one), joined like "Ctrl+Alt+B".
    public static string Describe(int modifiers, int key)
    {
        var parts = new List<string>();
        if ((modifiers & Control) != 0) parts.Add(KeyName(0x11));
        if ((modifiers & Alt) != 0) parts.Add(KeyName(0x12));
        if ((modifiers & Shift) != 0) parts.Add(KeyName(0x10));
        parts.Add(KeyName(key));
        return string.Join('+', parts);
    }

    private static string KeyName(int key)
    {
        var scan = MapVirtualKey((uint)key, 0);
        // Navigation keys share scan codes with the number pad; the extended bit picks the right name.
        var extended = key is >= 0x21 and <= 0x2E || key == 0x6F ? 1 << 24 : 0;
        var name = stackalloc char[64];
        var length = GetKeyNameText((int)(scan << 16) | extended, name, 64);
        return length > 0 ? new string(name, 0, length) : $"0x{key:X2}";
    }

    public static void Unregister()
    {
        if (_hwnd != 0) UnregisterHotKey(_hwnd, Id);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint OnMessage(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == WmHotkey && wParam == Id) _pressed?.Invoke();
        if (msg == WmDisplayChange || (msg == WmSettingChange && wParam == SpiSetWorkArea)) DisplayChanged?.Invoke();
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

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static partial uint MapVirtualKey(uint code, uint mapType);

    [LibraryImport("user32.dll", EntryPoint = "GetKeyNameTextW")]
    private static partial int GetKeyNameText(int lParam, char* name, int size);

    [LibraryImport("comctl32.dll")]
    private static partial nint DefSubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);
}
