// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Globalization;
using BlueGuard.Core.Devices;
using BlueGuard.Core.Protection;
using BlueGuard.Devices;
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
        ProtectionStatus.Disabled => Strings.StatusDisabled,
        _ => Strings.StatusProtected,
    };
}

// A Bluetooth device as the tray and the settings window show it. IsOutput: Windows plays sound through it.
// MicrophoneBlocked is null for one without a microphone.
internal sealed record DeviceUi(BluetoothDevice Device, DeviceActivity Activity, bool IsOutput = false, bool KeepAwake = false,
    bool? MicrophoneBlocked = null, bool DisconnectOnLock = false, bool ReconnectOnUnlock = false)
{
    public string Glyph => Device.Kind switch
    {
        DeviceKind.Headphones => "\uE7F6",
        DeviceKind.Headset => "\uE95B",
        DeviceKind.Speaker => "\uE7F5",
        DeviceKind.Phone => "\uE8EA",
        DeviceKind.Mouse => "\uE962",
        DeviceKind.Keyboard => "\uE765",
        DeviceKind.Gaming => "\uE7FC",
        _ => "\uE772",
    };

    // On its way counts as there, so a switch doesn't jump back while it's working.
    public bool IsOn => Activity switch
    {
        DeviceActivity.Connecting => true,
        DeviceActivity.Disconnecting => false,
        _ => Device.Connected,
    };

    // What's going on beyond connected or not; empty when nothing is.
    public string Progress => Activity switch
    {
        DeviceActivity.Connecting => Strings.DeviceConnecting,
        DeviceActivity.Disconnecting => Strings.DeviceDisconnecting,
        DeviceActivity.Failed => Strings.DeviceConnectFailed,
        _ => "",
    };

    // What it's doing, as a whole: "Connected · 80%".
    public string State => Progress.Length > 0 ? Progress
        : !Device.Connected ? Strings.DeviceNotConnected
        : Battery.Length > 0 ? $"{Strings.DeviceConnected} · {Battery}" : Strings.DeviceConnected;

    // The page in Windows' Settings with the most to set for it.
    public string SettingsPage => Device.Kind switch
    {
        _ when Device.CanConnect => "ms-settings:sound",
        DeviceKind.Phone => "ms-settings:mobile-devices",
        DeviceKind.Mouse => "ms-settings:mousetouchpad",
        DeviceKind.Keyboard => "ms-settings:typing",
        _ => "ms-settings:bluetooth",
    };

    public string Battery => Device.Battery is { } percent ? (percent / 100.0).ToString("P0", CultureInfo.CurrentCulture) : "";

    // Low and critical at the levels where Windows warns by default.
    public string BatteryLevel => Device.Battery switch { <= 10 => "Critical", <= 20 => "Low", _ => "Good" };
}

internal sealed record ShortcutUi(bool Enabled, string Keys, bool Available);

// Everything the tray and the settings window show, built in one place by App.SyncUi.
// Updated: BlueGuard has a new version whose news the user hasn't been pointed to.
internal sealed record UiState(
    bool ProtectionOn, RadioUi Bluetooth, RadioUi WiFi, bool RespectAirplaneMode, bool NotifyOnRestore, bool Startup,
    bool ReopenAfterToggle, ShortcutUi ProtectionShortcut, ShortcutUi HeadphonesShortcut, bool PauseOnEnergySaver,
    IReadOnlyList<DeviceUi> Devices, bool Updated = false)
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
            if (guarded.Any(r => r.Status is ProtectionStatus.NoAdapter or ProtectionStatus.AccessDenied or ProtectionStatus.Disabled)) return "Alert";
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
