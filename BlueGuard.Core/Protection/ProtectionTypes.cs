// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

namespace BlueGuard.Core.Protection;

public enum RadioType { Bluetooth, WiFi }

// What the user should see, in priority order: a broken setup outranks a pause.
public enum ProtectionStatus { Off, AccessDenied, NoAdapter, Disabled, Paused, Active }

// Disabled: a hardware switch or the firmware holds the radio off, so software can't turn it on.
public enum RadioAvailability { Available, NoAdapter, AccessDenied, Disabled }

public sealed class RadioRestoredEventArgs(RadioType radio, bool success) : EventArgs
{
    public RadioType Radio { get; } = radio;
    public bool Success { get; } = success;
}
