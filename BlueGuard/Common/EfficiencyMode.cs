// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.InteropServices;

namespace BlueGuard.Common;

// Windows' efficiency mode (the leaf in Task Manager): EcoQoS, which runs the process on efficient cores
// at low clock speeds, plus idle priority. Right for a tray app that only reacts to radio events;
// switched off while the settings window is open so it stays snappy.
internal static partial class EfficiencyMode
{
    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 0x1;
    private const uint IdlePriority = 0x40, NormalPriority = 0x20;

    public static void Set(bool on)
    {
        var state = new PowerThrottlingState { Version = 1, ControlMask = ExecutionSpeed, StateMask = on ? ExecutionSpeed : 0 };
        var process = GetCurrentProcess();
        SetProcessInformation(process, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf<PowerThrottlingState>());
        SetPriorityClass(process, on ? IdlePriority : NormalPriority);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState { public uint Version, ControlMask, StateMask; }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessInformation(nint process, int infoClass, ref PowerThrottlingState info, uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetPriorityClass(nint process, uint priority);
}
