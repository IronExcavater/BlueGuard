// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace BlueGuard.Devices;

internal sealed record Microphone(string Device, string Id, bool Blocked);

// Windows' microphones by the device they belong to. Blocking one is what Windows' sound settings call not
// allowing apps to use it: Windows remembers it, also while the device is away. Classic Bluetooth can't carry
// music and a microphone at once, so opening the microphone drops the sound to mono call quality.
internal static partial class Microphones
{
    private const int Capture = 1;
    private const uint Active = 1, Disabled = 2, Unplugged = 8;
    private const ushort GuidValue = 72; // VT_CLSID

    // DeviceInformation leaves out blocked ones, so these come from Core Audio itself.
    public static unsafe List<Microphone> Find()
    {
        var found = new List<Microphone>();
        try
        {
            var enumeratorClass = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
            var enumeratorInterface = typeof(IMMDeviceEnumerator).GUID;
            Marshal.ThrowExceptionForHR(CoCreateInstance(in enumeratorClass, 0, 1, in enumeratorInterface, out var enumerator));
            var endpoints = enumerator.EnumAudioEndpoints(Capture, Active | Disabled | Unplugged);
            var container = new PropertyKey { Set = new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), Id = 2 }; // PKEY_Device_ContainerId
            for (var i = 0u; i < endpoints.GetCount(); i++)
            {
                var endpoint = endpoints.Item(i);
                endpoint.OpenPropertyStore(0).GetValue(in container, out var value);
                if (value.Type == GuidValue) found.Add(new(((Guid*)value.Pointer)->ToString(), endpoint.GetId(), endpoint.GetState() == Disabled));
                PropVariantClear(ref value);
            }
        }
        catch (Exception)
        {
            // Sound isn't running, or a device went meanwhile. Without microphones there's nothing to block.
        }
        return found;
    }

    // ponytail: undocumented, like AudioOutputs.Use; if it goes, blocking does nothing.
    public static void Block(string id, bool block) => AudioOutputs.SetPolicy(AudioOutputs.SetEndpointVisibility, id, block ? 0 : 1);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out IMMDeviceEnumerator instance);

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(ref PropVariant value);
}

// Only as much of each interface as is used; the order of the methods is what counts.
[GeneratedComInterface, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal partial interface IMMDeviceEnumerator
{
    IMMDeviceCollection EnumAudioEndpoints(int dataFlow, uint states);
}

[GeneratedComInterface, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
internal partial interface IMMDeviceCollection
{
    uint GetCount();
    IMMDevice Item(uint index);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
internal partial interface IMMDevice
{
    nint Activate(in Guid iid, uint context, nint parameters);
    IPropertyStore OpenPropertyStore(uint access);
    string GetId();
    uint GetState();
}

[GeneratedComInterface, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
internal partial interface IPropertyStore
{
    uint GetCount();
    PropertyKey GetAt(uint index);
    void GetValue(in PropertyKey key, out PropVariant value);
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey
{
    public Guid Set;
    public uint Id;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropVariant
{
    public ushort Type, Reserved1, Reserved2, Reserved3;
    public nint Pointer, Rest;
}
