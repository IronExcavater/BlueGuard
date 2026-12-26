// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BlueGuard.Tray;

internal enum Shortcut { Protection = 1, Headphones }

// The system-wide shortcuts. Windows posts WM_HOTKEY to the window they're registered for, so that window
// (the hidden host window) is subclassed to catch it. It also hears display changes for the tray, and the
// PC being locked and unlocked.
internal static unsafe partial class GlobalHotkey
{
    // RegisterHotKey's MOD_* flags; the defaults are Ctrl+Alt+B and Ctrl+Alt+H.
    public const int Alt = 0x1, Control = 0x2, Shift = 0x4;
    public const int DefaultModifiers = Control | Alt;
    public static int DefaultKey(Shortcut shortcut) => shortcut == Shortcut.Protection ? 'B' : 'H';

    private const uint WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;

    private const uint WmSessionChange = 0x02B1;
    private const nint SessionLock = 7, SessionUnlock = 8;
    private const uint WmDisplayChange = 0x007E, WmSettingChange = 0x001A, SpiSetWorkArea = 0x002F;

    private static nint _hwnd;
    private static readonly Dictionary<Shortcut, Action> Pressed = [];

    // Monitors were added, removed, woke up or changed resolution, or the taskbar moved.
    public static event Action? DisplayChanged;
    public static event Action? Locked, Unlocked;

    public static void Attach(nint hwnd)
    {
        if (_hwnd != 0) return;
        _hwnd = hwnd;
        SetWindowSubclass(hwnd, &OnMessage, 1, 0);
        WTSRegisterSessionNotification(hwnd, 0); // for this user's session
    }

    // False when another app already holds the shortcut.
    // Call Attach first.
    public static bool Register(Shortcut shortcut, int modifiers, int key, Action pressed)
    {
        Pressed[shortcut] = pressed;
        Unregister(shortcut);
        return RegisterHotKey(_hwnd, (int)shortcut, (uint)modifiers | ModNoRepeat, (uint)key);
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
        if (length <= 0) return $"0x{key:X2}";
        // Some layouts name their keys in capitals ("CTRL").
        var text = new string(name, 0, length);
        var invariant = CultureInfo.InvariantCulture.TextInfo;
        return text == invariant.ToUpper(text) ? invariant.ToTitleCase(invariant.ToLower(text)) : text;
    }

    public static void Unregister(Shortcut shortcut)
    {
        if (_hwnd != 0) UnregisterHotKey(_hwnd, (int)shortcut);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint OnMessage(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == WmHotkey && Pressed.TryGetValue((Shortcut)(int)wParam, out var pressed)) pressed();
        if (msg == WmSessionChange && wParam == SessionLock) Locked?.Invoke();
        if (msg == WmSessionChange && wParam == SessionUnlock) Unlocked?.Invoke();
        if (msg == WmDisplayChange || (msg == WmSettingChange && wParam == SpiSetWorkArea)) DisplayChanged?.Invoke();
        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hwnd, int id);

    [LibraryImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSRegisterSessionNotification(nint hwnd, uint flags);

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
