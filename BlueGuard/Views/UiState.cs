// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Core.Protection;
using BlueGuard.Resources;

namespace BlueGuard.Views;

// One radio as the tray and the settings window show it. Status is Off while it isn't guarded.
internal sealed record RadioUi(RadioType Radio, bool Enabled, ProtectionStatus Status, DateTimeOffset? PausedUntil)
{
    public string Name => Radio == RadioType.Bluetooth ? Strings.RadioBluetooth : Strings.RadioWiFi;

    public bool IsGuarded => Status != ProtectionStatus.Off;

    // Short form, for the tray menu and tooltip.
    public string Summary => Status switch
    {
        ProtectionStatus.Paused => PausedUntil is { } until ? Strings.StatusPaused(until) : Strings.StatusPausedEnergySaver,
        ProtectionStatus.NoAdapter => Strings.StatusNoAdapter,
        ProtectionStatus.AccessDenied => Strings.StatusAccessDenied,
        _ => Strings.StatusProtected,
    };
}

// Everything the tray and the settings window show, built in one place by App.SyncUi.
internal sealed record UiState(
    bool ProtectionOn, RadioUi Bluetooth, RadioUi WiFi, bool RespectAirplaneMode, bool NotifyOnRestore, bool Startup,
    bool ReopenAfterToggle, bool HotkeyEnabled, string Shortcut, bool HotkeyAvailable, bool PauseOnEnergySaver)
{
    public IEnumerable<RadioUi> Radios => [Bluetooth, WiFi];

    // Pauses the user set, which Resume can end; an Energy Saver pause ends with Energy Saver.
    public bool AnyPaused => Radios.Any(r => r.PausedUntil is not null);

    // Matches the files in Assets/Status. Problems win over pauses; one guarded radio counts as active.
    public string StatusIcon
    {
        get
        {
            var guarded = Radios.Where(r => r.IsGuarded).ToList();
            if (guarded.Count == 0) return "Off";
            if (guarded.Any(r => r.Status is ProtectionStatus.NoAdapter or ProtectionStatus.AccessDenied)) return "Alert";
            return guarded.All(r => r.Status == ProtectionStatus.Paused) ? "Paused" : "Active";
        }
    }

    // Title-bar subtitle: only what the switch beside it can't say.
    public string Subtitle => StatusIcon switch
    {
        "Paused" => Strings.StatusPausedShort,
        "Alert" => Strings.StatusAttention,
        _ => "",
    };
}
