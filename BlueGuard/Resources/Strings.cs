// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Globalization;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.Resources;

namespace BlueGuard.Resources;

// Typed accessor for Resources.resw. Property names must match resource keys exactly —
// nameof() is used throughout so any mismatch is caught at compile time.
// GetForViewIndependentUse is required because some callers (e.g. notification events)
// run on background threads where no CoreWindow is available.
internal static class Strings
{
    private static readonly ResourceLoader Loader = ResourceLoader.GetForViewIndependentUse();

    // Comes with the strings, so the layout always matches the language actually shown.
    internal static FlowDirection FlowDirection => Enum.Parse<FlowDirection>(Loader.GetString(nameof(FlowDirection)));

    internal static string AppName => Loader.GetString(nameof(AppName));

    internal static string TrayMenuProtection => Loader.GetString(nameof(TrayMenuProtection));
    internal static string TrayMenuStartup => Loader.GetString(nameof(TrayMenuStartup));
    internal static string TrayMenuExit => Loader.GetString(nameof(TrayMenuExit));
    internal static string TrayMenuSettings => Loader.GetString(nameof(TrayMenuSettings));
    internal static string TrayMenuOpenSettings => Loader.GetString(nameof(TrayMenuOpenSettings));
    internal static string StateOn => Loader.GetString(nameof(StateOn));
    internal static string StateOff => Loader.GetString(nameof(StateOff));
    internal static string TrayMenuReopenAfterToggle => Loader.GetString(nameof(TrayMenuReopenAfterToggle));
    internal static string TrayMenuPause => Loader.GetString(nameof(TrayMenuPause));
    internal static string TrayMenuResume => Loader.GetString(nameof(TrayMenuResume));

    internal static string StatusProtected => Loader.GetString(nameof(StatusProtected));
    // DateTimeOffset.MaxValue is a pause with no end.
    internal static string StatusPaused(DateTimeOffset until) => until == DateTimeOffset.MaxValue
        ? Loader.GetString("StatusPausedIndefinitely")
        : Format(nameof(StatusPaused), until.ToLocalTime().ToString("t", CultureInfo.CurrentCulture));
    internal static string StatusNoAdapter => Loader.GetString(nameof(StatusNoAdapter));
    internal static string StatusAccessDenied => Loader.GetString(nameof(StatusAccessDenied));
    internal static string StatusDisabled => Loader.GetString(nameof(StatusDisabled));
    internal static string StatusPausedShort => Loader.GetString(nameof(StatusPausedShort));
    internal static string StatusAttention => Loader.GetString(nameof(StatusAttention));
    internal static string StatusOff => Loader.GetString(nameof(StatusOff));
    internal static string StatusLine(string radio, string status) => Format(nameof(StatusLine), radio, status);

    internal static string NotificationRestoredBody(string radio) => Format(nameof(NotificationRestoredBody), radio);
    internal static string NotificationRestoredBodyFailed(string radio) => Format(nameof(NotificationRestoredBodyFailed), radio);
    internal static string NotificationRestoredActionTurnOff => Loader.GetString(nameof(NotificationRestoredActionTurnOff));

    internal static string ProtectionTip => Loader.GetString(nameof(ProtectionTip));
    internal static string SettingsPauseRadio(string radio) => Format(nameof(SettingsPauseRadio), radio);
    internal static string SettingsResumeRadio(string radio) => Format(nameof(SettingsResumeRadio), radio);
    internal static string SettingsRadioDescription(string radio) => Format(nameof(SettingsRadioDescription), radio);
    internal static string SettingsNoAdapterDescription => Loader.GetString(nameof(SettingsNoAdapterDescription));
    internal static string SettingsDisabledDescription => Loader.GetString(nameof(SettingsDisabledDescription));
    internal static string SettingsAirplaneHeader => Loader.GetString(nameof(SettingsAirplaneHeader));
    internal static string SettingsAirplaneDescription => Loader.GetString(nameof(SettingsAirplaneDescription));
    internal static string SettingsNotifyHeader => Loader.GetString(nameof(SettingsNotifyHeader));
    internal static string SettingsNotifyDescription => Loader.GetString(nameof(SettingsNotifyDescription));
    internal static string SettingsReopenDescription => Loader.GetString(nameof(SettingsReopenDescription));
    internal static string SettingsStartupDescription => Loader.GetString(nameof(SettingsStartupDescription));
    internal static string SettingsAccessDeniedDescription => Loader.GetString(nameof(SettingsAccessDeniedDescription));
    internal static string SettingsOpenPrivacySettings => Loader.GetString(nameof(SettingsOpenPrivacySettings));
    internal static string SettingsPauseButton => Loader.GetString(nameof(SettingsPauseButton));
    internal static string PauseFor15Minutes => Loader.GetString(nameof(PauseFor15Minutes));
    internal static string PauseFor1Hour => Loader.GetString(nameof(PauseFor1Hour));
    internal static string PauseFor4Hours => Loader.GetString(nameof(PauseFor4Hours));
    internal static string PauseUntilResumed => Loader.GetString(nameof(PauseUntilResumed));
    internal static string SettingsHotkeyHeader => Loader.GetString(nameof(SettingsHotkeyHeader));
    internal static string SettingsHotkeyDescription => Loader.GetString(nameof(SettingsHotkeyDescription));
    internal static string SettingsHeadphonesHotkeyHeader => Loader.GetString(nameof(SettingsHeadphonesHotkeyHeader));
    internal static string SettingsHeadphonesHotkeyDescription => Loader.GetString(nameof(SettingsHeadphonesHotkeyDescription));
    internal static string SettingsHotkeyRecording => Loader.GetString(nameof(SettingsHotkeyRecording));
    internal static string SettingsHotkeyChange => Loader.GetString(nameof(SettingsHotkeyChange));
    internal static string SettingsHotkeyInUse(string keys) => Format(nameof(SettingsHotkeyInUse), keys);
    internal static string StatusPausedEnergySaver => Loader.GetString(nameof(StatusPausedEnergySaver));
    internal static string SettingsEnergySaverHeader => Loader.GetString(nameof(SettingsEnergySaverHeader));
    internal static string SettingsEnergySaverDescription => Loader.GetString(nameof(SettingsEnergySaverDescription));
    internal static string StatusOn => Loader.GetString(nameof(StatusOn));

    internal static string MoreOptions => Loader.GetString(nameof(MoreOptions));
    internal static string CloseWindow => Loader.GetString(nameof(CloseWindow));
    internal static string OpenBluetoothSettings => Loader.GetString(nameof(OpenBluetoothSettings));
    internal static string OpenWiFiSettings => Loader.GetString(nameof(OpenWiFiSettings));
    internal static string AboutWhatsNew(string version) => Format(nameof(AboutWhatsNew), version);
    internal static string AboutSourceCode => Loader.GetString(nameof(AboutSourceCode));
    internal static string AboutReportIssue => Loader.GetString(nameof(AboutReportIssue));

    internal static string RadioBluetooth => Loader.GetString(nameof(RadioBluetooth));
    internal static string RadioWiFi => Loader.GetString(nameof(RadioWiFi));

    internal static string SectionDevices => Loader.GetString(nameof(SectionDevices));
    internal static string DeviceConnected => Loader.GetString(nameof(DeviceConnected));
    internal static string DeviceConnect => Loader.GetString(nameof(DeviceConnect));
    internal static string DeviceDisconnect => Loader.GetString(nameof(DeviceDisconnect));
    internal static string DeviceConnecting => Loader.GetString(nameof(DeviceConnecting));
    internal static string DeviceDisconnecting => Loader.GetString(nameof(DeviceDisconnecting));
    internal static string DeviceConnectFailed => Loader.GetString(nameof(DeviceConnectFailed));
    internal static string DeviceConnectFailedBody(string device) => Format(nameof(DeviceConnectFailedBody), device);
    internal static string DeviceConnectTip(string device) => Format(nameof(DeviceConnectTip), device);
    internal static string DeviceDisconnectTip(string device) => Format(nameof(DeviceDisconnectTip), device);

    internal static string DeviceNotConnected => Loader.GetString(nameof(DeviceNotConnected));
    internal static string DeviceSettings => Loader.GetString(nameof(DeviceSettings));
    internal static string DeviceOptions(string device) => Format(nameof(DeviceOptions), device);
    internal static string DeviceUseForSound => Loader.GetString(nameof(DeviceUseForSound));
    internal static string DeviceKeepAwake => Loader.GetString(nameof(DeviceKeepAwake));
    internal static string DeviceKeepAwakeTip => Loader.GetString(nameof(DeviceKeepAwakeTip));
    internal static string DeviceBlockMicrophone => Loader.GetString(nameof(DeviceBlockMicrophone));
    internal static string DeviceBlockMicrophoneTip => Loader.GetString(nameof(DeviceBlockMicrophoneTip));
    internal static string DeviceDisconnectOnLock => Loader.GetString(nameof(DeviceDisconnectOnLock));
    internal static string DeviceReconnectOnUnlock => Loader.GetString(nameof(DeviceReconnectOnUnlock));
    internal static string OpenSoundSettings => Loader.GetString(nameof(OpenSoundSettings));

    internal static string SectionBehavior => Loader.GetString(nameof(SectionBehavior));
    internal static string SectionStartup => Loader.GetString(nameof(SectionStartup));

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Loader.GetString(key), args);
}
