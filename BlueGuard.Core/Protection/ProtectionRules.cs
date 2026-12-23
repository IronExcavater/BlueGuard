// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

namespace BlueGuard.Core.Protection;

public static class ProtectionRules
{
    public static ProtectionStatus Resolve(bool enabled, bool paused, RadioAvailability availability) =>
        !enabled ? ProtectionStatus.Off
        : availability == RadioAvailability.AccessDenied ? ProtectionStatus.AccessDenied
        : availability == RadioAvailability.NoAdapter ? ProtectionStatus.NoAdapter
        : availability == RadioAvailability.Disabled ? ProtectionStatus.Disabled
        : paused ? ProtectionStatus.Paused
        : ProtectionStatus.Active;

    // Airplane mode switches every radio off on purpose; turning one back on would fight the user.
    public static bool ShouldRestore(bool paused, bool airplaneModeOn, bool respectAirplaneMode) =>
        !paused && !(airplaneModeOn && respectAirplaneMode);
}
