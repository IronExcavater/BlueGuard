// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Core.Protection;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace BlueGuard.Protection;

// Keeps every radio of one kind switched on; a PC can have built-in Wi-Fi and a USB adapter. The Radio
// objects are re-acquired whenever a radio device arrives or leaves and after resume: at sign-in an
// adapter can show up after we start, and a Radio from before sleep or a driver reset can silently stop
// raising StateChanged.
internal sealed class RadioGuard(RadioKind kind, Func<bool> shouldRestore)
{
    // ponytail: fixed settle delay so airplane mode's flag is written before we check it. Raise it if that races.
    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(750);

    private const int RestoreAttempts = 3;

    private readonly SemaphoreSlim _lock = new(1, 1);
    private DeviceWatcher? _watcher;
    private IReadOnlyList<Radio> _radios = [];
    private int _restoring;

    public bool IsRunning { get; private set; }
    public RadioAvailability Availability { get; private set; }

    public event EventHandler<bool>? Restored;
    public event EventHandler? Changed;

    public async Task StartAsync()
    {
        if (IsRunning) return;
        IsRunning = true;

        _watcher = DeviceInformation.CreateWatcher(Radio.GetDeviceSelector());
        _watcher.Added += (sender, _) => OnDevicesChanged(sender);
        _watcher.Removed += (sender, _) => OnDevicesChanged(sender);
        _watcher.Start();

        await RefreshAsync();
    }

    public async Task StopAsync()
    {
        IsRunning = false;
        _watcher?.Stop();
        _watcher = null;

        await _lock.WaitAsync();
        try { Detach(); }
        finally { _lock.Release(); }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task RefreshAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (!IsRunning) return;
            var (denied, radios) = await FindAsync(kind);
            Detach();
            _radios = radios;
            foreach (var radio in radios) radio.StateChanged += OnStateChanged;
            Availability = denied ? RadioAvailability.AccessDenied : AvailabilityOf(radios);
        }
        finally { _lock.Release(); }

        Changed?.Invoke(this, EventArgs.Empty);

        // Covers radios that went off while we weren't watching: before start, asleep or paused.
        if (_radios.Any(IsOff))
            await RestoreAsync();
    }

    // The guard must already be stopped, or it would turn the radio straight back on.
    public async Task TurnOffAsync()
    {
        var (_, radios) = await FindAsync(kind);
        foreach (var radio in radios.Where(r => r.State == RadioState.On))
            await radio.SetStateAsync(RadioState.Off);
    }

    private static async Task<(bool Denied, IReadOnlyList<Radio>)> FindAsync(RadioKind kind)
    {
        if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return (true, []);
        return (false, [.. (await Radio.GetRadiosAsync()).Where(r => r.Kind == kind)]);
    }

    private static RadioAvailability AvailabilityOf(IReadOnlyList<Radio> radios) =>
        radios.Count == 0 ? RadioAvailability.NoAdapter
        : radios.All(r => r.State == RadioState.Disabled) ? RadioAvailability.Disabled
        : RadioAvailability.Available;

    // A radio whose adapter has just gone can throw.
    private static bool IsOff(Radio radio)
    {
        try { return radio.State == RadioState.Off; }
        catch (Exception) { return false; }
    }

    private void Detach()
    {
        foreach (var radio in _radios) radio.StateChanged -= OnStateChanged;
        _radios = [];
    }

    // The initial enumeration reports every existing radio as Added; StartAsync already covers those.
    private void OnDevicesChanged(DeviceWatcher sender)
    {
        if (sender.Status == DeviceWatcherStatus.EnumerationCompleted)
            _ = RefreshAsync();
    }

    private async void OnStateChanged(Radio sender, object args)
    {
        // A hardware switch may have disabled or freed it.
        if (_radios is { Count: > 0 } radios)
        {
            try { Availability = AvailabilityOf(radios); }
            catch (Exception) { } // an adapter is going; the watcher's refresh sorts it out
            Changed?.Invoke(this, EventArgs.Empty);
        }
        if (IsOff(sender))
            await RestoreAsync();
    }

    // A refresh and a StateChanged can both see the same Off; only one restores and notifies.
    private async Task RestoreAsync()
    {
        if (Interlocked.Exchange(ref _restoring, 1) == 1) return;
        try
        {
            bool restored = false, failed = false;
            // A driver that's still resetting can refuse or throw, so it gets a few tries, each after a longer wait.
            for (var attempt = 1; attempt <= RestoreAttempts; attempt++)
            {
                await Task.Delay(SettleDelay * attempt);
                failed = false;
                if (!IsRunning || !shouldRestore()) break;

                // Read afresh each time: a refresh may have replaced the radios meanwhile.
                foreach (var radio in _radios.Where(IsOff))
                {
                    try
                    {
                        if (await radio.SetStateAsync(RadioState.On) == RadioAccessStatus.Allowed) restored = true;
                        else failed = true;
                    }
                    catch (Exception)
                    {
                        failed = true;
                    }
                }
                // Another radio may have gone off meanwhile.
                if (!failed && !_radios.Any(IsOff)) break;
            }
            if (failed || restored) Restored?.Invoke(this, !failed);
        }
        finally { _restoring = 0; }
    }
}
