// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

namespace BlueGuard.Core.Devices;

public enum DeviceKind { Headphones, Headset, Speaker, Phone, Mouse, Keyboard, Gaming, Other }

// One paired connection. A device can have two, classic and Low Energy, sharing an Id.
public sealed record DeviceLink(string Id, string Name, bool LowEnergy, bool Connected, IReadOnlyList<string> Categories);

public sealed record DeviceBattery(string Id, bool LowEnergy, int Percent);

public sealed record BluetoothDevice(string Id, string Name, DeviceKind Kind, bool Connected, int? Battery, bool CanConnect);

public static class DeviceList
{
    // What's worth showing: everything connected, and headphones or speakers that could be.
    // Connectable holds the devices whose audio Windows can connect and disconnect on request.
    public static List<BluetoothDevice> Build(IEnumerable<DeviceLink> links, IReadOnlyCollection<DeviceBattery> batteries, IReadOnlySet<string> connectable)
    {
        var devices = new List<BluetoothDevice>();
        foreach (var device in links.GroupBy(l => l.Id))
        {
            var kind = KindOf(device.SelectMany(l => l.Categories));
            var canConnect = connectable.Contains(device.Key) && kind <= DeviceKind.Speaker;
            // Earbuds can keep their Low Energy link after their audio, which is classic, disconnects.
            var classicOnly = canConnect && device.Any(l => !l.LowEnergy);
            var connected = device.Where(l => l.Connected && !(classicOnly && l.LowEnergy)).ToList();
            if (connected.Count == 0 && !canConnect) continue;

            var name = connected.Concat(device.OrderBy(l => l.LowEnergy)).Select(l => l.Name).FirstOrDefault(n => n.Length > 0);
            if (name is null) continue;

            // Windows keeps the last level after a disconnect, so only a live link's counts. A phone reports over
            // both: Low Energy gives the exact level, classic only bars, and not always when they change.
            var battery = batteries.Where(b => b.Id == device.Key && b.Percent is >= 0 and <= 100
                    && connected.Count > 0 && device.Any(l => l.Connected && l.LowEnergy == b.LowEnergy))
                .OrderByDescending(b => b.LowEnergy).FirstOrDefault();
            devices.Add(new(device.Key, name, kind, connected.Count > 0, battery?.Percent, canConnect));
        }
        // By kind, then name: connecting one doesn't shuffle the rest.
        return [.. devices.OrderBy(d => d.Kind).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(d => d.Id)];
    }

    // The device a shortcut means: headphones that are connected, or else the last ones that were.
    public static BluetoothDevice? ForShortcut(IEnumerable<BluetoothDevice> devices, string lastUsed) =>
        devices.Where(d => d.CanConnect).OrderByDescending(d => d.Connected).ThenByDescending(d => d.Id == lastUsed).FirstOrDefault();

    // Windows' own category names, such as Audio.Headphone or Communication.Headset.Bluetooth.
    private static DeviceKind KindOf(IEnumerable<string> categories)
    {
        var kinds = categories.Select(c =>
            c.StartsWith("Audio.Headphone") ? DeviceKind.Headphones
            : c.StartsWith("Communication.Headset") || c.StartsWith("Audio.Headset") ? DeviceKind.Headset
            : c.StartsWith("Audio.") ? DeviceKind.Speaker
            : c.StartsWith("Communication.Phone") ? DeviceKind.Phone
            : c.StartsWith("Input.Mouse") ? DeviceKind.Mouse
            : c.StartsWith("Input.Keyboard") ? DeviceKind.Keyboard
            : c.StartsWith("Input.Gaming") ? DeviceKind.Gaming
            : DeviceKind.Other);
        return kinds.DefaultIfEmpty(DeviceKind.Other).Min();
    }
}
