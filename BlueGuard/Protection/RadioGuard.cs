// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Core.Protection;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace BlueGuard.Protection;

// Keeps one kind of radio switched on. The Radio object is re-acquired whenever a radio device
// arrives or leaves and after resume: at sign-in the adapter can show up after we start, and a
// Radio from before sleep or a driver reset can silently stop raising StateChanged.
internal sealed class RadioGuard(RadioKind kind, Func<bool> shouldRestore)
{
    // ponytail: fixed settle delay so airplane mode's flag is written before we check it. Raise it if that races.
    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(750);

    private const int RestoreAttempts = 3;

    private readonly SemaphoreSlim _lock = new(1, 1);
    private DeviceWatcher? _watcher;
    private Radio? _radio;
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
        Radio? radio;
        await _lock.WaitAsync();
        try
        {
            if (!IsRunning) return;
            Detach();
            (Availability, radio) = await FindAsync(kind);
            _radio = radio;
            if (radio is not null)
                radio.StateChanged += OnStateChanged;
        }
        finally { _lock.Release(); }

        Changed?.Invoke(this, EventArgs.Empty);

        // Covers a radio that went off while we weren't watching: before start, asleep or paused.
        if (radio?.State == RadioState.Off)
            await RestoreAsync();
    }

    // The guard must already be stopped, or it would turn the radio straight back on.
    public async Task TurnOffAsync()
    {
        var (_, radio) = await FindAsync(kind);
        if (radio is not null)
            await radio.SetStateAsync(RadioState.Off);
    }

    private static async Task<(RadioAvailability, Radio?)> FindAsync(RadioKind kind)
    {
        if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed)
            return (RadioAvailability.AccessDenied, null);

        var radio = (await Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == kind);
        return (radio is null ? RadioAvailability.NoAdapter : RadioAvailability.Available, radio);
    }

    private void Detach()
    {
        _radio?.StateChanged -= OnStateChanged;
        _radio = null;
    }

    // The initial enumeration reports every existing radio as Added; StartAsync already covers those.
    private void OnDevicesChanged(DeviceWatcher sender)
    {
        if (sender.Status == DeviceWatcherStatus.EnumerationCompleted)
            _ = RefreshAsync();
    }

    private async void OnStateChanged(Radio sender, object args)
    {
        if (sender.State == RadioState.Off)
            await RestoreAsync();
    }

    // A refresh and a StateChanged can both see the same Off; only one restores and notifies.
    private async Task RestoreAsync()
    {
        if (Interlocked.Exchange(ref _restoring, 1) == 1) return;
        try
        {
            // A driver that's still resetting can refuse or throw, so it gets a few tries, each after a longer wait.
            for (var attempt = 1; attempt <= RestoreAttempts; attempt++)
            {
                await Task.Delay(SettleDelay * attempt);
                try
                {
                    // Read afresh each time: a refresh may have replaced the radio meanwhile.
                    if (!IsRunning || _radio is not { State: RadioState.Off } radio || !shouldRestore()) return;
                    if (await radio.SetStateAsync(RadioState.On) != RadioAccessStatus.Allowed) continue;
                }
                catch (Exception)
                {
                    continue;
                }
                Restored?.Invoke(this, true);
                return;
            }
            Restored?.Invoke(this, false);
        }
        finally { _restoring = 0; }
    }
}
