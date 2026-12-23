// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace BlueGuard.Devices;

// Asks Windows' Bluetooth audio driver to connect or disconnect a paired device, as its own Settings do
// (KSPROPSETID_BtAudio in ksmedia.h). Headphones have one filter for music and one for calls.
internal static partial class BluetoothAudio
{
    // Every Bluetooth audio filter: KSCATEGORY_AUDIO interfaces on a Bluetooth bus.
    public const string Selector =
        "System.Devices.InterfaceClassGuid:=\"{6994AD04-93EF-11D0-A3CC-00A0C9223196}\" AND System.Devices.DeviceInstanceId:~<\"BTH\"";

    private const uint GenericReadWrite = 0xC0000000, ShareReadWrite = 3, OpenExisting = 3;
    private const uint IoctlKsProperty = 0x2F0003, TypeGet = 1;
    private const uint OneShotReconnect = 0, OneShotDisconnect = 1;

    // Returns before the device has connected; whether it does shows in its connection state.
    public static void Request(string filter, bool connect)
    {
        using var handle = CreateFile(filter, GenericReadWrite, ShareReadWrite, 0, OpenExisting, 0, 0);
        if (handle.IsInvalid) return;
        var property = new KsProperty
        {
            Set = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"),
            Id = connect ? OneShotReconnect : OneShotDisconnect,
            Flags = TypeGet,
        };
        DeviceIoControl(handle, IoctlKsProperty, in property, (uint)Marshal.SizeOf<KsProperty>(), 0, 0, out _, 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KsProperty
    {
        public Guid Set;
        public uint Id, Flags;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, in KsProperty input, uint inputSize, nint output, uint outputSize, out uint returned, nint overlapped);
}
