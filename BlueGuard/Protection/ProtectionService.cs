// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Core.Protection;
using BlueGuard.Core.Settings;
using Microsoft.Win32;
using Microsoft.Windows.System.Power;
using Windows.Devices.Radios;

namespace BlueGuard.Protection;

internal sealed class ProtectionService : IProtectionService
{
    // ponytail: undocumented but long-stable flag the Radio Management service keeps (1 = airplane mode on).
    private const string AirplaneModeKey = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\RadioManagement\SystemRadioState";

    private readonly AppSettings _settings;
    private readonly Dictionary<RadioType, RadioGuard> _guards = [];

    // Pauses are set from the UI thread and expire on the thread pool.
    private readonly Dictionary<RadioType, (DateTimeOffset Until, CancellationTokenSource Cts)> _pauses = [];

    public ProtectionService(AppSettings settings)
    {
        _settings = settings;
        foreach (var (type, kind) in new[] { (RadioType.Bluetooth, RadioKind.Bluetooth), (RadioType.WiFi, RadioKind.WiFi) })
        {
            var guard = _guards[type] = new RadioGuard(kind, () => ShouldRestore(type));
            guard.Changed += (_, _) => RaiseChanged();
            guard.Restored += (_, success) => Restored?.Invoke(this, new RadioRestoredEventArgs(type, success));

            if (settings.IsPausedUntilResumed(type))
                _pauses[type] = (DateTimeOffset.MaxValue, new CancellationTokenSource());
        }

        PowerManager.SystemSuspendStatusChanged += OnSuspendStatusChanged;
        PowerManager.EnergySaverStatusChanged += (_, _) => OnEnergySaverChanged();
    }

    public bool IsEnabled { get; private set; }

    public event EventHandler<RadioRestoredEventArgs>? Restored;
    public event EventHandler? Changed;

    public ProtectionStatus GetStatus(RadioType radio)
    {
        var guard = _guards[radio];
        return ProtectionRules.Resolve(IsEnabled && guard.IsRunning, IsPaused(radio), guard.Availability);
    }

    public DateTimeOffset? PausedUntil(RadioType radio)
    {
        lock (_pauses) return _pauses.TryGetValue(radio, out var pause) ? pause.Until : null;
    }

    public async Task StartAsync()
    {
        IsEnabled = true;
        foreach (var (type, guard) in _guards)
            if (IsWanted(type)) await guard.StartAsync();
        RaiseChanged();
    }

    public async Task StopAsync()
    {
        IsEnabled = false;
        foreach (var (type, guard) in _guards)
        {
            ClearPause(type);
            await guard.StopAsync();
        }
        RaiseChanged();
    }

    public async Task SetRadioEnabledAsync(RadioType radio, bool enabled)
    {
        if (enabled && IsEnabled) await _guards[radio].StartAsync();
        else if (!enabled)
        {
            ClearPause(radio);
            await _guards[radio].StopAsync();
        }
    }

    public void Pause(RadioType radio, TimeSpan duration)
    {
        var cts = new CancellationTokenSource();
        lock (_pauses)
        {
            if (_pauses.TryGetValue(radio, out var old)) old.Cts.Cancel();
            // Timeout.InfiniteTimeSpan pauses until Resume; MaxValue never counts as expired.
            _pauses[radio] = (duration == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : DateTimeOffset.Now + duration, cts);
        }
        _settings.SetPausedUntilResumed(radio, duration == Timeout.InfiniteTimeSpan);
        RaiseChanged();

        if (duration == Timeout.InfiniteTimeSpan) return;
        _ = Task.Delay(duration, cts.Token).ContinueWith(
            _ => Resume(radio), cts.Token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    public void Resume(RadioType radio)
    {
        if (!ClearPause(radio)) return;
        RaiseChanged();

        // A radio switched off during the pause comes back now.
        if (_guards[radio].IsRunning) _ = _guards[radio].RefreshAsync();
    }

    public async Task TurnOffAsync(RadioType radio)
    {
        ClearPause(radio);
        await _guards[radio].StopAsync();
        await _guards[radio].TurnOffAsync();
    }

    private bool IsWanted(RadioType radio) =>
        radio == RadioType.Bluetooth ? _settings.ProtectBluetooth : _settings.ProtectWiFi;

    private bool ShouldRestore(RadioType radio) =>
        ProtectionRules.ShouldRestore(
            paused: IsPaused(radio),
            airplaneModeOn: Registry.GetValue(AirplaneModeKey, "", 0) is 1,
            respectAirplaneMode: _settings.RespectAirplaneMode);

    // Energy Saver counts as a pause while the user wants it to; it has no end time of its own.
    private bool IsPaused(RadioType radio) => PausedUntil(radio) is not null || EnergySaverPause;

    public bool EnergySaverPause => _settings.PauseOnEnergySaver && PowerManager.EnergySaverStatus == EnergySaverStatus.On;

    // Also called when the setting changes. Radios switched off meanwhile come back once it ends.
    public void OnEnergySaverChanged()
    {
        RaiseChanged();
        if (!EnergySaverPause)
            foreach (var guard in _guards.Values.Where(g => g.IsRunning))
                _ = guard.RefreshAsync();
    }

    private void OnSuspendStatusChanged(object? sender, object e)
    {
        if (PowerManager.SystemSuspendStatus is not (SystemSuspendStatus.AutoResume or SystemSuspendStatus.ManualResume))
            return;

        // Pause timers may not fire on time across sleep, so expired pauses are dropped here.
        lock (_pauses)
            foreach (var (radio, pause) in _pauses.Where(p => p.Value.Until <= DateTimeOffset.Now).ToList())
            {
                pause.Cts.Cancel();
                _pauses.Remove(radio);
            }
        RaiseChanged();

        foreach (var guard in _guards.Values.Where(g => g.IsRunning))
            _ = guard.RefreshAsync();
    }

    private bool ClearPause(RadioType radio)
    {
        lock (_pauses)
        {
            if (!_pauses.Remove(radio, out var pause)) return false;
            pause.Cts.Cancel();
            _settings.SetPausedUntilResumed(radio, false);
            return true;
        }
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
