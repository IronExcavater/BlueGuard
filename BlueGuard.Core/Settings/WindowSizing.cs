// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

namespace BlueGuard.Core.Settings;

// The settings window's size and layout, in units that grow with the Windows text size.
public static class WindowSizing
{
    public const double DefaultWidth = 500, MinWidth = 330, MaxWidth = 760, MinHeight = 240;

    // Below the first, the title bar drops its status and a row's wide controls go under its text; below the
    // second, the title bar's switch drops its label too.
    public const double NarrowBelow = 450, CompactBelow = 400;

    private const double Margins = 40, TileWidth = 200, TileGap = 8;

    public static int TileColumns(double width) =>
        Math.Clamp((int)((width - Margins + TileGap) / (TileWidth + TileGap)), 1, 3);

    // A window edge or corner is being dragged. edge is WM_SIZING's: 1 left, 2 right, 3 top, 6 bottom, corners
    // are their sums. contentHeight gives the height that shows everything at a width; the window is never
    // taller, and stays that tall when only its width is dragged, if it was (fitted).
    public static (int Left, int Top, int Right, int Bottom) Drag((int Left, int Top, int Right, int Bottom) rect, int edge,
        int minWidth, int maxWidth, int minHeight, bool fitted, Func<int, int> contentHeight)
    {
        var (left, top, right, bottom) = rect;
        var width = Math.Clamp(right - left, minWidth, Math.Max(minWidth, maxWidth));
        if (edge is 1 or 4 or 7) left = right - width;
        else right = left + width;

        var content = contentHeight(width);
        var height = fitted && edge is 1 or 2 ? content : Math.Min(Math.Max(bottom - top, minHeight), content);
        if (edge is 3 or 4 or 5) top = bottom - height;
        else bottom = top + height;
        return (left, top, right, bottom);
    }
}
