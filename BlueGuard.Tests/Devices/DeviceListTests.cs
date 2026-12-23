// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Core.Devices;

namespace BlueGuard.Tests.Devices;

public class DeviceListTests
{
    private static DeviceLink Link(string id, bool lowEnergy, bool connected, string category) => new(id, id, lowEnergy, connected, [category]);

    [Fact]
    public void ListsConnectedDevicesAndAudioThatCouldConnect()
    {
        var list = DeviceList.Build(
        [
            Link("mouse", true, true, "Input.Mouse"),
            Link("pad", true, false, "Input.Gaming"),
            Link("phone", false, false, "Communication.Phone"),
            Link("speaker", false, false, "Audio.Speaker"),
            Link("buds", false, true, "Audio.Headphone"),
        ], [], new HashSet<string> { "phone", "speaker", "buds" });

        Assert.Equal(["buds", "speaker", "mouse"], list.Select(d => d.Id));
        Assert.Equal([true, false, true], list.Select(d => d.Connected));
        Assert.Equal([true, true, false], list.Select(d => d.CanConnect));
    }

    [Fact]
    public void MergesLinksAndTakesTheLiveLinksBattery()
    {
        var phone = Assert.Single(DeviceList.Build(
            [Link("phone", false, false, "Communication.Phone"), Link("phone", true, true, "Communication.Phone")],
            [new("phone", false, 10), new("phone", true, 70)], new HashSet<string>()));
        Assert.Equal(70, phone.Battery);
    }

    [Fact]
    public void AudioCountsAsDisconnectedWhileOnlyLowEnergyIsLeft()
    {
        var buds = Assert.Single(DeviceList.Build(
            [Link("buds", false, false, "Audio.Headphone"), Link("buds", true, true, "Audio.Headphone")],
            [new("buds", true, 70)], new HashSet<string> { "buds" }));
        Assert.False(buds.Connected);
        Assert.Null(buds.Battery);
    }
}
