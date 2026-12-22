// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Core.Protection;

namespace BlueGuard.Core.Settings;

public sealed class AppSettings(ISettingsStore store)
{
    public bool ProtectionEnabled
    {
        get => store.Get(nameof(ProtectionEnabled), defaultValue: true);
        set => store.Set(nameof(ProtectionEnabled), value);
    }

    public bool LaunchAtStartup
    {
        get => store.Get(nameof(LaunchAtStartup), defaultValue: false);
        set => store.Set(nameof(LaunchAtStartup), value);
    }

    public bool ReopenAfterToggle
    {
        get => store.Get(nameof(ReopenAfterToggle), defaultValue: true);
        set => store.Set(nameof(ReopenAfterToggle), value);
    }

    public bool ProtectBluetooth
    {
        get => store.Get(nameof(ProtectBluetooth), defaultValue: true);
        set => store.Set(nameof(ProtectBluetooth), value);
    }

    public bool ProtectWiFi
    {
        get => store.Get(nameof(ProtectWiFi), defaultValue: false);
        set => store.Set(nameof(ProtectWiFi), value);
    }

    public bool NotifyOnRestore
    {
        get => store.Get(nameof(NotifyOnRestore), defaultValue: true);
        set => store.Set(nameof(NotifyOnRestore), value);
    }

    public bool HotkeyEnabled
    {
        get => store.Get(nameof(HotkeyEnabled), defaultValue: true);
        set => store.Set(nameof(HotkeyEnabled), value);
    }

    // A pause "until I resume" outlasts the app; timed pauses don't.
    public bool IsPausedUntilResumed(RadioType radio) => store.Get($"{radio}PausedUntilResumed", defaultValue: false);

    public void SetPausedUntilResumed(RadioType radio, bool value) => store.Set($"{radio}PausedUntilResumed", value);

    public bool RespectAirplaneMode
    {
        get => store.Get(nameof(RespectAirplaneMode), defaultValue: true);
        set => store.Set(nameof(RespectAirplaneMode), value);
    }
}
