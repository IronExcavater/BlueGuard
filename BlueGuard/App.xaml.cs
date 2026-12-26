// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.InteropServices;
using BlueGuard.Common;
using BlueGuard.Core.Devices;
using BlueGuard.Core.Protection;
using BlueGuard.Core.Settings;
using BlueGuard.Core.Startup;
using BlueGuard.Devices;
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
using Package = Windows.ApplicationModel.Package;

namespace BlueGuard;

public partial class App : Application
{
    private static readonly TimeSpan PauseDuration = TimeSpan.FromHours(1);
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly NotificationService _notifications = new();

    private HostWindow? _host;
    private SettingsWindow? _window;
    private AppSettings _settings = null!;
    private ProtectionService _protection = null!;
    private IStartupService _startup = null!;
    private TrayService _tray = null!;
    private DeviceService _devices = null!;
    private bool _startupEnabled;
    private KeepAwake _keepAwake = null!;
    private readonly HashSet<Shortcut> _taken = []; // shortcuts another app holds
    private bool _locked;
    private List<string> _connectedAtLock = [];

    public App() => InitializeComponent();

    internal static string Version
    {
        get
        {
            var v = Package.Current.Id.Version;
            return $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
#if DEBUG
        if (StoreCapture.Requested)
        {
            StoreCapture.Run();
            return;
        }
#endif
        _settings = new AppSettings(new LocalSettingsStore());
        if (_settings.SeenVersion.Length == 0) _settings.SeenVersion = Version; // nothing is news on a first run
        _protection = new ProtectionService(_settings);
        _startup = new StartupService();
        _tray = new TrayService();
        _devices = new DeviceService(_dispatcher);
        _keepAwake = new KeepAwake(_dispatcher);

        _host = new HostWindow();
        _host.Activate();

        _protection.Changed += (_, _) => _dispatcher.TryEnqueue(SyncUi);
        _protection.Restored += OnRestored;

        _devices.Changed += (_, _) => OnDevicesChanged();
        _devices.ConnectFailed += (_, name) =>
        {
            // The window says so itself; from the tray, its menu has usually closed by now.
            if (_window is null) _notifications.ShowBrief(Strings.DeviceConnectFailedBody(name));
        };

        _tray.Protection.Toggled += (_, on) => SetProtection(on);
        _tray.Bluetooth.Toggled += (_, on) => SetRadio(RadioType.Bluetooth, on);
        _tray.WiFi.Toggled += (_, on) => SetRadio(RadioType.WiFi, on);
        _tray.Startup.Toggled += (_, on) => SetStartup(on);
        _tray.KeepOpen.Toggled += (_, on) => { _settings.ReopenAfterToggle = on; SyncUi(); };
        _tray.PauseRequested += (_, duration) => PauseAll(duration);
        _tray.ResumeRequested += (_, _) => ResumeAll();
        _tray.ToggleProtectionRequested += (_, _) => SetProtection(!_settings.ProtectionEnabled);
        _tray.SettingsRequested += (_, _) => ShowSettings();
        _tray.DeviceToggled += (_, id) => ToggleDevice(id);
        _tray.Opened += (_, _) => _devices.Refresh();
        _tray.ExitRequested += (_, _) => ExitApp();

        EfficiencyMode.Set(true);
        var host = WinRT.Interop.WindowNative.GetWindowHandle(_host);
        GlobalHotkey.Attach(host);
        GlobalHotkey.DisplayChanged += () => _tray.OnDisplayChanged(host);
        GlobalHotkey.Locked += OnLocked;
        GlobalHotkey.Unlocked += OnUnlocked;
        ApplyShortcuts();
        _startupEnabled = await _startup.IsEnabledAsync();
        SyncUi();
        _devices.Start();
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

    // Synced after as well: a click that changed nothing has still flipped the tray's switch.
    private void ToggleDevice(string id)
    {
        _devices.Toggle(id);
        SyncUi();
    }

    private void OnLocked()
    {
        _locked = true;
        _connectedAtLock = [.. _devices.Devices.Where(d => d.CanConnect && d.Connected).Select(d => d.Id)];
        foreach (var id in _connectedAtLock.Where(_settings.DisconnectsOnLock))
            _ = _devices.SetConnectedAsync(id, false);
    }

    // Only what was connected when the PC locked, so headphones put away before that stay away.
    private void OnUnlocked()
    {
        _locked = false;
        foreach (var id in _connectedAtLock.Where(_settings.ReconnectsOnUnlock)) Reconnect(id);
        _connectedAtLock = [];

        // Tried again, as Bluetooth can take a while to wake up with the PC. The device may also just not
        // be here, which is no reason for a message.
        async void Reconnect(string id)
        {
            for (var tries = 0; tries < 3 && !_locked && !await _devices.SetConnectedAsync(id, true, quiet: true); tries++)
                await Task.Delay(ReconnectDelay);
        }
    }

    private void OnDevicesChanged()
    {
        if (_devices.Devices.FirstOrDefault(d => d.CanConnect && d.Connected) is { } headphones && headphones.Id != _settings.LastHeadphones)
            _settings.LastHeadphones = headphones.Id;
        SyncUi();
    }

    private void OnDeviceCommand(string id, DeviceCommand command)
    {
        switch (command)
        {
            case DeviceCommand.Toggle:
                _devices.Toggle(id);
                break;
            case DeviceCommand.UseForSound:
                if (_devices.OutputOf(id) is { } output) AudioOutputs.Use(output);
                break;
            case DeviceCommand.KeepAwake:
                _settings.SetKeepsAwake(id, !_settings.KeepsAwake(id));
                break;
            case DeviceCommand.BlockMicrophone:
                _devices.BlockMicrophone(id, _devices.MicrophoneBlocked(id) is false);
                break;
            case DeviceCommand.DisconnectOnLock:
                _settings.SetDisconnectsOnLock(id, !_settings.DisconnectsOnLock(id));
                break;
            case DeviceCommand.ReconnectOnUnlock:
                _settings.SetReconnectsOnUnlock(id, !_settings.ReconnectsOnUnlock(id));
                break;
        }
        SyncUi();
    }

    private void ToggleHeadphones()
    {
        if (DeviceList.ForShortcut(_devices.Devices, _settings.LastHeadphones) is not { } device)
        {
            ShowSettings(); // none paired, or Bluetooth is off; the window shows which
            return;
        }
        _notifications.ShowBrief(Strings.StatusLine(device.Name, device.Connected ? Strings.DeviceDisconnecting : Strings.DeviceConnecting));
        ToggleDevice(device.Id);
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

    private (bool Enabled, int Modifiers, int Key) KeysOf(Shortcut shortcut)
    {
        var (enabled, modifiers, key) = shortcut == Shortcut.Protection
            ? (_settings.HotkeyEnabled, _settings.HotkeyModifiers, _settings.HotkeyKey)
            : (_settings.HeadphonesHotkeyEnabled, _settings.HeadphonesHotkeyModifiers, _settings.HeadphonesHotkeyKey);
        return (enabled, modifiers is 0 ? GlobalHotkey.DefaultModifiers : modifiers, key is 0 ? GlobalHotkey.DefaultKey(shortcut) : key);
    }

    private void ApplyShortcuts()
    {
        _taken.Clear();
        // Nothing on screen changes much when the tray is hidden, so the shortcuts say what they did.
        Apply(Shortcut.Protection, () =>
        {
            SetProtection(!_settings.ProtectionEnabled);
            _notifications.ShowBrief(_settings.ProtectionEnabled ? Strings.StatusOn : Strings.StatusOff);
        });
        Apply(Shortcut.Headphones, ToggleHeadphones);

        void Apply(Shortcut shortcut, Action pressed)
        {
            var (enabled, modifiers, key) = KeysOf(shortcut);
            if (!enabled) GlobalHotkey.Unregister(shortcut);
            else if (!GlobalHotkey.Register(shortcut, modifiers, key, pressed)) _taken.Add(shortcut);
        }
    }

    private void ShowSettings()
    {
        if (_window is null)
        {
            _window = new SettingsWindow { UserSize = (_settings.WindowWidth, _settings.WindowHeight) };
            _window.Resized += (_, size) => (_settings.WindowWidth, _settings.WindowHeight) = size;
            _window.ProtectionToggled += (_, on) => SetProtection(on);
            _window.RadioToggled += (_, e) => SetRadio(e.Radio, e.On);
            _window.PauseRequested += (_, e) => _protection.Pause(e.Radio, e.Duration);
            _window.ResumeRequested += (_, radio) => _protection.Resume(radio);
            _window.DeviceCommanded += (_, e) => OnDeviceCommand(e.Id, e.Command);
            _window.AirplaneToggled += (_, on) => { _settings.RespectAirplaneMode = on; SyncUi(); };
            _window.NotifyToggled += (_, on) => { _settings.NotifyOnRestore = on; SyncUi(); };
            _window.NewsSeen += (_, _) => { _settings.SeenVersion = Version; SyncUi(); };
            _window.ExitRequested += (_, _) => ExitApp();
            _window.StartupToggled += (_, on) => SetStartup(on);
            _window.ReopenToggled += (_, on) => { _settings.ReopenAfterToggle = on; SyncUi(); };
            _window.EnergySaverToggled += (_, on) => { _settings.PauseOnEnergySaver = on; _protection.OnEnergySaverChanged(); };
            _window.ShortcutToggled += (_, e) =>
            {
                if (e.Shortcut == Shortcut.Protection) _settings.HotkeyEnabled = e.On;
                else _settings.HeadphonesHotkeyEnabled = e.On;
                ApplyShortcuts();
                SyncUi();
            };
            _window.ShortcutChanged += (_, e) =>
            {
                if (e.Shortcut == Shortcut.Protection) (_settings.HotkeyModifiers, _settings.HotkeyKey) = (e.Modifiers, e.Key);
                else (_settings.HeadphonesHotkeyModifiers, _settings.HeadphonesHotkeyKey) = (e.Modifiers, e.Key);
                ApplyShortcuts();
                SyncUi();
            };
            // While a new shortcut is being typed, the old ones mustn't fire (and swallow the keys).
            _window.ShortcutRecording += (_, recording) =>
            {
                if (recording) UnregisterShortcuts();
                else ApplyShortcuts();
                SyncUi();
            };
            _window.Closed += (_, _) =>
            {
                _window = null;
                _devices.OnShow = false;
                EfficiencyMode.Set(true);
            };
        }

        EfficiencyMode.Set(false);
        SyncUi();
        _devices.Refresh();
        _devices.OnShow = true;
        _window.Activate();
        // Activate alone leaves a window that's already open behind others.
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(_window));
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);

    // One place pushes state to the tray and the window, so neither can drift from the other.
    private void SyncUi()
    {
        var output = AudioOutputs.Current;
        var state = new UiState(
            ProtectionOn: _protection.IsEnabled || _settings.ProtectionEnabled,
            Bluetooth: Radio(RadioType.Bluetooth, _settings.ProtectBluetooth),
            WiFi: Radio(RadioType.WiFi, _settings.ProtectWiFi),
            RespectAirplaneMode: _settings.RespectAirplaneMode,
            NotifyOnRestore: _settings.NotifyOnRestore,
            Startup: _startupEnabled,
            ReopenAfterToggle: _settings.ReopenAfterToggle,
            ProtectionShortcut: Keys(Shortcut.Protection),
            HeadphonesShortcut: Keys(Shortcut.Headphones),
            PauseOnEnergySaver: _settings.PauseOnEnergySaver,
            Devices: [.. _devices.Devices.Select(d => new DeviceUi(d, _devices.ActivityOf(d.Id),
                IsOutput: _devices.OutputOf(d.Id) is { } o && o == output,
                KeepAwake: d.CanConnect && _settings.KeepsAwake(d.Id),
                MicrophoneBlocked: _devices.MicrophoneBlocked(d.Id),
                DisconnectOnLock: d.CanConnect && _settings.DisconnectsOnLock(d.Id),
                ReconnectOnUnlock: d.CanConnect && _settings.ReconnectsOnUnlock(d.Id)))],
            Updated: _settings.SeenVersion != Version);

        _keepAwake.Set(state.Devices.Where(d => d.KeepAwake && d.Device.Connected).Select(d => _devices.OutputOf(d.Device.Id)).OfType<string>());
        _tray.Update(state);
        _window?.Update(state);
    }

    private ShortcutUi Keys(Shortcut shortcut)
    {
        var (enabled, modifiers, key) = KeysOf(shortcut);
        return new(enabled, GlobalHotkey.Describe(modifiers, key), !_taken.Contains(shortcut));
    }

    private static void UnregisterShortcuts()
    {
        foreach (var shortcut in Enum.GetValues<Shortcut>()) GlobalHotkey.Unregister(shortcut);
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
            _notifications.Show(e.Radio.ToString(), Strings.NotificationRestoredBodyFailed(name), OnToast);
            return;
        }

        // Failures always notify; successes only if the user wants to hear about them.
        if (!_settings.NotifyOnRestore) return;
        _notifications.Show(e.Radio.ToString(), Strings.NotificationRestoredBody(name), OnToast,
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
        UnregisterShortcuts();
        _tray.Dispose();
        Exit();
    }
}
