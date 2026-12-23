// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Core.Protection;

namespace BlueGuard.Tests.Protection;

public class ProtectionRulesTests
{
    [Theory]
    [InlineData(false, false, RadioAvailability.Available, ProtectionStatus.Off)]
    [InlineData(false, true, RadioAvailability.AccessDenied, ProtectionStatus.Off)]
    [InlineData(true, true, RadioAvailability.AccessDenied, ProtectionStatus.AccessDenied)]
    [InlineData(true, true, RadioAvailability.NoAdapter, ProtectionStatus.NoAdapter)]
    [InlineData(true, true, RadioAvailability.Disabled, ProtectionStatus.Disabled)]
    [InlineData(true, false, RadioAvailability.Disabled, ProtectionStatus.Disabled)]
    [InlineData(true, true, RadioAvailability.Available, ProtectionStatus.Paused)]
    [InlineData(true, false, RadioAvailability.Available, ProtectionStatus.Active)]
    public void Resolve(bool enabled, bool paused, RadioAvailability availability, ProtectionStatus expected) =>
        Assert.Equal(expected, ProtectionRules.Resolve(enabled, paused, availability));

    [Theory]
    [InlineData(false, false, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, true, false)]
    [InlineData(false, true, false, true)]
    public void ShouldRestore(bool paused, bool airplane, bool respect, bool expected) =>
        Assert.Equal(expected, ProtectionRules.ShouldRestore(paused, airplane, respect));

}
