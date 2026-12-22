// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

namespace BlueGuard.Core.Protection;

public interface IProtectionService
{
    bool IsEnabled { get; }

    event EventHandler<RadioRestoredEventArgs>? Restored;

    // Raised from background threads whenever a radio's status or pause changes.
    event EventHandler? Changed;

    ProtectionStatus GetStatus(RadioType radio);
    DateTimeOffset? PausedUntil(RadioType radio);

    Task StartAsync();
    Task StopAsync();

    Task SetRadioEnabledAsync(RadioType radio, bool enabled);

    // Each radio pauses on its own; resuming brings back a radio switched off meanwhile.
    void Pause(RadioType radio, TimeSpan duration);
    void Resume(RadioType radio);

    // Stops guarding the radio and turns it off — the "Turn off anyway" path.
    Task TurnOffAsync(RadioType radio);
}
