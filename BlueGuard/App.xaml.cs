// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Common;
using BlueGuard.Core.Protection;
using BlueGuard.Core.Settings;
using BlueGuard.Core.Startup;
using BlueGuard.Notifications;
using BlueGuard.Protection;
using BlueGuard.Resources;
using BlueGuard.Settings;
using BlueGuard.Startup;
using BlueGuard.Tray;
using BlueGuard.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace BlueGuard;

public partial class App : Application
{
    private static readonly TimeSpan PauseDuration = TimeSpan.FromHours(1);

    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly NotificationService _notifications = new();

    private HostWindow? _host;
    private SettingsWindow? _window;
    private AppSettings _settings = null!;
    private ProtectionService _protection = null!;
    private IStartupService _startup = null!;
    private TrayService _tray = null!;
    private bool _startupEnabled;
    private bool _hotkeyAvailable;

    public App() => InitializeComponent();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        _settings = new AppSettings(new LocalSettingsStore());
        _protection = new ProtectionService(_settings);
        _startup = new StartupService();
        _tray = new TrayService();

        _host = new HostWindow();
        _host.Activate();

        _protection.Changed += (_, _) => _dispatcher.TryEnqueue(SyncUi);
        _protection.Restored += OnRestored;

        _tray.Protection.Toggled += (_, on) => SetProtection(on);
        _tray.Bluetooth.Toggled += (_, on) => SetRadio(RadioType.Bluetooth, on);
        _tray.WiFi.Toggled += (_, on) => SetRadio(RadioType.WiFi, on);
        _tray.Startup.Toggled += (_, on) => SetStartup(on);
        _tray.KeepOpen.Toggled += (_, on) => { _settings.ReopenAfterToggle = on; SyncUi(); };
        _tray.PauseRequested += (_, duration) => PauseAll(duration);
        _tray.ResumeRequested += (_, _) => ResumeAll();
        _tray.ToggleProtectionRequested += (_, _) => SetProtection(!_settings.ProtectionEnabled);
        _tray.SettingsRequested += (_, _) => ShowSettings();
        _tray.ExitRequested += (_, _) => ExitApp();

        EfficiencyMode.Set(true);
        var host = WinRT.Interop.WindowNative.GetWindowHandle(_host);
        GlobalHotkey.Attach(host);
        GlobalHotkey.DisplayChanged += () => _tray.OnDisplayChanged(host);
        ApplyHotkey();
        _startupEnabled = await _startup.IsEnabledAsync();
        SyncUi();
        _tray.Create();

        // Later launches are redirected here by Program.Main. Sign-in launches stay in the tray.
        var instance = AppInstance.GetCurrent();
        instance.Activated += (_, _) => _dispatcher.TryEnqueue(ShowSettings);
        if (instance.GetActivatedEventArgs().Kind != ExtendedActivationKind.StartupTask)
            ShowSettings();

        if (_settings.ProtectionEnabled)
            await _protection.StartAsync();
    }

    private async void SetProtection(bool on)
    {
        _settings.ProtectionEnabled = on;
        if (on) await _protection.StartAsync();
        else await _protection.StopAsync();
    }

    private async void SetStartup(bool on)
    {
        if (await _startup.SetEnabledAsync(on))
            _settings.LaunchAtStartup = on;
        _startupEnabled = await _startup.IsEnabledAsync();
        SyncUi();
    }

    private async void SetRadio(RadioType radio, bool on)
    {
        if (radio == RadioType.Bluetooth) _settings.ProtectBluetooth = on;
        else _settings.ProtectWiFi = on;
        await _protection.SetRadioEnabledAsync(radio, on);
        SyncUi();
    }

    // The tray pauses or resumes every guarded radio at once; the window does one at a time.
    private void PauseAll(TimeSpan duration)
    {
        foreach (var radio in Enum.GetValues<RadioType>().Where(r => _protection.GetStatus(r) == ProtectionStatus.Active))
            _protection.Pause(radio, duration);
    }

    private void ResumeAll()
    {
        foreach (var radio in Enum.GetValues<RadioType>())
            _protection.Resume(radio);
    }

    private int HotkeyModifiers => _settings.HotkeyModifiers is 0 ? GlobalHotkey.DefaultModifiers : _settings.HotkeyModifiers;
    private int HotkeyKey => _settings.HotkeyKey is 0 ? GlobalHotkey.DefaultKey : _settings.HotkeyKey;

    private void ApplyHotkey()
    {
        _hotkeyAvailable = true;
        if (!_settings.HotkeyEnabled)
        {
            GlobalHotkey.Unregister();
            return;
        }
        _hotkeyAvailable = GlobalHotkey.Register(HotkeyModifiers, HotkeyKey, () =>
        {
            // Nothing on screen changes much when the tray is hidden, so the shortcut says what it did.
            SetProtection(!_settings.ProtectionEnabled);
            _notifications.ShowBrief(_settings.ProtectionEnabled ? Strings.StatusOn : Strings.StatusOff);
        });
    }

    private void ShowSettings()
    {
        if (_window is null)
        {
            _window = new SettingsWindow();
            _window.ProtectionToggled += (_, on) => SetProtection(on);
            _window.RadioToggled += (_, e) => SetRadio(e.Radio, e.On);
            _window.PauseRequested += (_, e) => _protection.Pause(e.Radio, e.Duration);
            _window.ResumeRequested += (_, radio) => _protection.Resume(radio);
            _window.AirplaneToggled += (_, on) => { _settings.RespectAirplaneMode = on; SyncUi(); };
            _window.NotifyToggled += (_, on) => { _settings.NotifyOnRestore = on; SyncUi(); };
            _window.ExitRequested += (_, _) => ExitApp();
            _window.StartupToggled += (_, on) => SetStartup(on);
            _window.ReopenToggled += (_, on) => { _settings.ReopenAfterToggle = on; SyncUi(); };
            _window.EnergySaverToggled += (_, on) => { _settings.PauseOnEnergySaver = on; _protection.OnEnergySaverChanged(); };
            _window.HotkeyToggled += (_, on) => { _settings.HotkeyEnabled = on; ApplyHotkey(); SyncUi(); };
            _window.ShortcutChanged += (_, keys) =>
            {
                (_settings.HotkeyModifiers, _settings.HotkeyKey) = keys;
                ApplyHotkey();
                SyncUi();
            };
            // While a new shortcut is being typed, the old one mustn't fire (and swallow the keys).
            _window.ShortcutRecording += (_, recording) =>
            {
                if (recording) GlobalHotkey.Unregister();
                else ApplyHotkey();
                SyncUi();
            };
            _window.Closed += (_, _) =>
            {
                _window = null;
                EfficiencyMode.Set(true);
            };
        }

        EfficiencyMode.Set(false);
        SyncUi();
        _window.Activate();
#if DEBUG
        _ = CaptureStoreScreenshotsAsync(_window).ContinueWith(t => System.IO.File.WriteAllText(
            System.IO.Path.Combine(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, "capture-error.txt"), t.Exception!.ToString()),
            TaskContinuationOptions.OnlyOnFaulted);
#endif
    }

#if DEBUG
    // Creating LocalState\capture makes the next settings window render Store screenshots into it, once:
    // the "done" file it leaves stops later windows from showing sample states. Delete it to capture again.
    private async Task CaptureStoreScreenshotsAsync(SettingsWindow window)
    {
        if (await global::Windows.Storage.ApplicationData.Current.LocalFolder.TryGetItemAsync("capture")
            is not global::Windows.Storage.StorageFolder folder || await folder.TryGetItemAsync("done") is not null) return;

        await Task.Delay(1500);
        var wifi = new RadioUi(RadioType.WiFi, true, ProtectionStatus.Active, null);
        UiState Sample(RadioUi bluetooth) => new(true, bluetooth, wifi,
            RespectAirplaneMode: true, NotifyOnRestore: true, Startup: true, ReopenAfterToggle: true,
            HotkeyEnabled: true, Shortcut: GlobalHotkey.Describe(GlobalHotkey.DefaultModifiers, GlobalHotkey.DefaultKey),
            HotkeyAvailable: true, PauseOnEnergySaver: false);

        var active = Sample(new RadioUi(RadioType.Bluetooth, true, ProtectionStatus.Active, null));
        var paused = Sample(new RadioUi(RadioType.Bluetooth, true, ProtectionStatus.Paused, DateTimeOffset.Now.AddHours(1)));
        await window.CaptureAsync(folder, "active-dark", active, ElementTheme.Dark);
        await window.CaptureAsync(folder, "active-light", active, ElementTheme.Light);
        await window.CaptureAsync(folder, "paused-dark", paused, ElementTheme.Dark);
        await window.CaptureAsync(folder, "paused-light", paused, ElementTheme.Light);

        // The tray menu, with its Pause submenu open beside it.
        using var tray = new TrayService();
        tray.Update(active);
        var pause = tray.Menu.Items.OfType<Microsoft.UI.Xaml.Controls.MenuFlyoutSubItem>().First();
        foreach (var theme in new[] { ElementTheme.Dark, ElementTheme.Light })
        {
            var suffix = theme == ElementTheme.Dark ? "dark" : "light";
            await window.CaptureMenuAsync(folder, $"tray-{suffix}", tray.Menu.Items, theme, highlight: pause);
            await window.CaptureMenuAsync(folder, $"tray-pause-{suffix}", pause.Items, theme);
        }
        await folder.CreateFileAsync("done");
        window.Close();
    }
#endif

    // One place pushes state to the tray and the window, so neither can drift from the other.
    private void SyncUi()
    {
        var state = new UiState(
            ProtectionOn: _protection.IsEnabled || _settings.ProtectionEnabled,
            Bluetooth: Radio(RadioType.Bluetooth, _settings.ProtectBluetooth),
            WiFi: Radio(RadioType.WiFi, _settings.ProtectWiFi),
            RespectAirplaneMode: _settings.RespectAirplaneMode,
            NotifyOnRestore: _settings.NotifyOnRestore,
            Startup: _startupEnabled,
            ReopenAfterToggle: _settings.ReopenAfterToggle,
            HotkeyEnabled: _settings.HotkeyEnabled,
            Shortcut: GlobalHotkey.Describe(HotkeyModifiers, HotkeyKey),
            HotkeyAvailable: _hotkeyAvailable,
            PauseOnEnergySaver: _settings.PauseOnEnergySaver);

        _tray.Update(state);
        _window?.Update(state);
    }

    private RadioUi Radio(RadioType radio, bool enabled) =>
        new(radio, enabled, _protection.GetStatus(radio), _protection.PausedUntil(radio));

    private static string RadioName(RadioType radio) =>
        radio == RadioType.Bluetooth ? Strings.RadioBluetooth : Strings.RadioWiFi;

    // Raised on a background thread; toast callbacks also arrive on one.
    private void OnRestored(object? sender, RadioRestoredEventArgs e)
    {
        var name = RadioName(e.Radio);
        void OnToast(string argument) => _dispatcher.TryEnqueue(() => HandleToast(argument, e.Radio));

        if (!e.Success)
        {
            _notifications.Show(Strings.NotificationRestoredBodyFailed(name), OnToast);
            return;
        }

        // Failures always notify; successes only if the user wants to hear about them.
        if (!_settings.NotifyOnRestore) return;
        _notifications.Show(Strings.NotificationRestoredBody(name), OnToast,
            (Strings.TrayMenuPause, NotificationService.PauseArgument),
            (Strings.NotificationRestoredActionTurnOff, NotificationService.TurnOffArgument));
    }

    private async void HandleToast(string argument, RadioType radio)
    {
        switch (argument)
        {
            case NotificationService.PauseArgument:
                _protection.Pause(radio, PauseDuration);
                break;
            case NotificationService.TurnOffArgument:
                if (radio == RadioType.Bluetooth) _settings.ProtectBluetooth = false;
                else _settings.ProtectWiFi = false;
                await _protection.TurnOffAsync(radio);
                SyncUi();
                break;
            default:
                ShowSettings();
                break;
        }
    }

    private void ExitApp()
    {
        _window?.Close();
        GlobalHotkey.Unregister();
        _tray.Dispose();
        Exit();
    }
}
