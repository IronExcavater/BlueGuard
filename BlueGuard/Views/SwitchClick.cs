// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace BlueGuard.Views;

// ToggleSwitch flips on its knob's Tapped gesture, which WinUI drops for quick clicks
// (microsoft-ui-xaml#3796), so a fast click often does nothing. This flips it on pointer release
// instead and swallows the Tapped, so a slow click doesn't flip it twice. Dragging the knob is untouched.
internal static class SwitchClick
{
    private const double ClickSlop = 8; // further than this between press and release is a drag

    public static void Attach(ToggleSwitch toggle)
    {
        Point? pressedAt = null;
        var wasOn = false;

        toggle.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            var point = e.GetCurrentPoint(toggle);
            pressedAt = point.Properties.IsLeftButtonPressed ? point.Position : null;
            wasOn = toggle.IsOn;
        }), handledEventsToo: true);

        toggle.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, e) =>
        {
            if (pressedAt is not { } from) return;
            pressedAt = null;
            var to = e.GetCurrentPoint(toggle).Position;
            // A drag past halfway has already flipped it; a short drag that let go is no click.
            if (!toggle.IsEnabled || toggle.IsOn != wasOn || Math.Abs(to.X - from.X) > ClickSlop || Math.Abs(to.Y - from.Y) > ClickSlop)
                return;
            if (to.X < 0 || to.Y < 0 || to.X > toggle.ActualWidth || to.Y > toggle.ActualHeight) return;
            toggle.IsOn = !toggle.IsOn;
        }), handledEventsToo: true);

        toggle.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, _) => pressedAt = null), handledEventsToo: true);

        // The knob's Thumb toggles in its own Tapped handler unless the event comes to it handled;
        // its template root raises Tapped first.
        toggle.Loaded += (_, _) =>
        {
            if (FindThumb(toggle) is { } thumb && VisualTreeHelper.GetChildrenCount(thumb) > 0
                && VisualTreeHelper.GetChild(thumb, 0) is UIElement root)
                root.Tapped += (_, e) => e.Handled = true;
        };
    }

    private static Thumb? FindThumb(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as Thumb ?? FindThumb(child)) is { } thumb) return thumb;
        }
        return null;
    }
}
