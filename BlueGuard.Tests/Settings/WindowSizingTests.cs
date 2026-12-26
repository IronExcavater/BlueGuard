// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Core.Settings;

namespace BlueGuard.Tests.Settings;

public class WindowSizingTests
{
    [Theory]
    [InlineData(320, 1)]
    [InlineData(WindowSizing.NarrowBelow - 5, 1)]
    [InlineData(WindowSizing.NarrowBelow, 2)]
    [InlineData(WindowSizing.DefaultWidth, 2)]
    [InlineData(WindowSizing.MaxWidth, 3)]
    [InlineData(2000, 3)]
    public void DevicesTakeTheColumnsThatFit(double width, int columns) =>
        Assert.Equal(columns, WindowSizing.TileColumns(width));

    // Limits of 320 to 760 wide and 240 high, where 400,000 / width is the height that shows everything.
    [Theory]
    [InlineData(2, 100, 100, 500, 900, true, 100, 100, 500, 1100)] // narrower, and taller to still fit
    [InlineData(1, 200, 100, 600, 900, true, 200, 100, 600, 1100)] // the same from the left
    [InlineData(2, 100, 100, 500, 400, false, 100, 100, 500, 400)] // a chosen height is kept
    [InlineData(6, 100, 100, 600, 400, true, 100, 100, 600, 400)]  // shorter
    [InlineData(6, 100, 100, 600, 1500, true, 100, 100, 600, 900)] // never taller than what's in it
    [InlineData(3, 100, 880, 600, 900, true, 100, 660, 600, 900)]  // too short from the top: the bottom stays
    [InlineData(1, 550, 100, 600, 900, true, 280, 100, 600, 1350)] // too narrow from the left: the right stays
    [InlineData(8, 100, 100, 1500, 400, true, 100, 100, 860, 400)] // too wide from a corner
    public void DraggingKeepsWithinLimits(int edge, int left, int top, int right, int bottom, bool fitted,
        int newLeft, int newTop, int newRight, int newBottom) =>
        Assert.Equal((newLeft, newTop, newRight, newBottom),
            WindowSizing.Drag((left, top, right, bottom), edge, 320, 760, 240, fitted, width => 400_000 / width));
}
