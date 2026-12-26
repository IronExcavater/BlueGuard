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

    // RegisterHotKey modifier flags and virtual-key code; 0 means the default, Ctrl+Alt+B.
    public int HotkeyModifiers
    {
        get => store.Get(nameof(HotkeyModifiers), defaultValue: 0);
        set => store.Set(nameof(HotkeyModifiers), value);
    }

    public int HotkeyKey
    {
        get => store.Get(nameof(HotkeyKey), defaultValue: 0);
        set => store.Set(nameof(HotkeyKey), value);
    }

    public bool PauseOnEnergySaver
    {
        get => store.Get(nameof(PauseOnEnergySaver), defaultValue: false);
        set => store.Set(nameof(PauseOnEnergySaver), value);
    }

    // The shortcut that connects or disconnects headphones; the default is Ctrl+Alt+H.
    public bool HeadphonesHotkeyEnabled
    {
        get => store.Get(nameof(HeadphonesHotkeyEnabled), defaultValue: false);
        set => store.Set(nameof(HeadphonesHotkeyEnabled), value);
    }

    public int HeadphonesHotkeyModifiers
    {
        get => store.Get(nameof(HeadphonesHotkeyModifiers), defaultValue: 0);
        set => store.Set(nameof(HeadphonesHotkeyModifiers), value);
    }

    public int HeadphonesHotkeyKey
    {
        get => store.Get(nameof(HeadphonesHotkeyKey), defaultValue: 0);
        set => store.Set(nameof(HeadphonesHotkeyKey), value);
    }

    // The headphones connected most recently, which the shortcut brings back.
    public string LastHeadphones
    {
        get => store.Get(nameof(LastHeadphones), defaultValue: "");
        set => store.Set(nameof(LastHeadphones), value);
    }

    // Per device, by its id.
    public bool KeepsAwake(string device) => store.Get($"KeepAwake {device}", defaultValue: false);

    public void SetKeepsAwake(string device, bool value) => store.Set($"KeepAwake {device}", value);

    public bool DisconnectsOnLock(string device) => store.Get($"DisconnectOnLock {device}", defaultValue: false);

    public void SetDisconnectsOnLock(string device, bool value) => store.Set($"DisconnectOnLock {device}", value);

    public bool ReconnectsOnUnlock(string device) => store.Get($"ReconnectOnUnlock {device}", defaultValue: false);

    public void SetReconnectsOnUnlock(string device, bool value) => store.Set($"ReconnectOnUnlock {device}", value);

    // The version whose news the user has been pointed to; empty before the first run.
    public string SeenVersion
    {
        get => store.Get(nameof(SeenVersion), defaultValue: "");
        set => store.Set(nameof(SeenVersion), value);
    }

    // A pause "until I resume" outlasts the app; timed pauses don't.
    public bool IsPausedUntilResumed(RadioType radio) => store.Get($"{radio}PausedUntilResumed", defaultValue: false);

    public void SetPausedUntilResumed(RadioType radio, bool value) => store.Set($"{radio}PausedUntilResumed", value);

    // The settings window's size if the user changed it; 0 is the window's own.
    public int WindowWidth
    {
        get => store.Get(nameof(WindowWidth), defaultValue: 0);
        set => store.Set(nameof(WindowWidth), value);
    }

    public int WindowHeight
    {
        get => store.Get(nameof(WindowHeight), defaultValue: 0);
        set => store.Set(nameof(WindowHeight), value);
    }

    public bool RespectAirplaneMode
    {
        get => store.Get(nameof(RespectAirplaneMode), defaultValue: true);
        set => store.Set(nameof(RespectAirplaneMode), value);
    }
}
