// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace BlueGuard.Views;

// The small status icon Windows draws in the corner of a window's taskbar button.
// Source-generated COM, because trimmed Release builds have no built-in COM interop.
internal static partial class TaskbarOverlay
{
    private static readonly Guid TaskbarListClsid = new("56FDF344-FD6D-11d0-958A-006097C9A090");
    private static ITaskbarList3? _taskbar;

    public static void Set(nint hwnd, string icoPath, string description)
    {
        _taskbar ??= Create();
        var size = 16 * (int)GetDpiForWindow(hwnd) / 96;
        var icon = LoadImage(0, icoPath, ImageIcon, size, size, LoadFromFile);
        if (icon == 0) return;

        // The taskbar keeps its own copy, so ours can go straight away.
        _taskbar.SetOverlayIcon(hwnd, icon, description);
        DestroyIcon(icon);
    }

    private static ITaskbarList3 Create()
    {
        var iid = typeof(ITaskbarList3).GUID;
        Marshal.ThrowExceptionForHR(CoCreateInstance(TaskbarListClsid, 0, ClsctxInprocServer, iid, out var ptr));
        try
        {
            var taskbar = (ITaskbarList3)new StrategyBasedComWrappers().GetOrCreateObjectForComInstance(ptr, CreateObjectFlags.None);
            taskbar.HrInit();
            return taskbar;
        }
        finally { Marshal.Release(ptr); }
    }

    private const uint ClsctxInprocServer = 1;
    private const uint ImageIcon = 1;
    private const uint LoadFromFile = 0x10;

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint LoadImage(nint instance, string name, uint type, int cx, int cy, uint load);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hwnd);

    // ITaskbarList, ITaskbarList2 and ITaskbarList3 flattened in vtable order; only the ends are used.
    [GeneratedComInterface, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf")]
    internal partial interface ITaskbarList3
    {
        void HrInit();
        void AddTab(nint hwnd);
        void DeleteTab(nint hwnd);
        void ActivateTab(nint hwnd);
        void SetActiveAlt(nint hwnd);
        void MarkFullscreenWindow(nint hwnd, int fullscreen);
        void SetProgressValue(nint hwnd, ulong completed, ulong total);
        void SetProgressState(nint hwnd, int flags);
        void RegisterTab(nint tab, nint mdi);
        void UnregisterTab(nint tab);
        void SetTabOrder(nint tab, nint insertBefore);
        void SetTabActive(nint tab, nint mdi, uint reserved);
        void ThumbBarAddButtons(nint hwnd, uint count, nint buttons);
        void ThumbBarUpdateButtons(nint hwnd, uint count, nint buttons);
        void ThumbBarSetImageList(nint hwnd, nint imageList);
        void SetOverlayIcon(nint hwnd, nint icon, [MarshalAs(UnmanagedType.LPWStr)] string description);
    }
}
