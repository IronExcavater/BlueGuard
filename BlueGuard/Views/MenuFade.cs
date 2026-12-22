// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace BlueGuard.Views;

// WinUI menus animate open but vanish on close. This fades them out first, submenus included.
internal static class MenuFade
{
    private static readonly Duration FadeDuration = TimeSpan.FromMilliseconds(100);

    // True while a menu is fading out.
    public static bool IsFading { get; private set; }

    // Holds each close of the flyout until its menus have faded.
    public static void Attach(FlyoutBase flyout)
    {
        bool fading = false, faded = false;
        flyout.Closing += (_, e) =>
        {
            // Kept open by another handler (the tray's "keep open"), or the close that follows the fade.
            if (e.Cancel || faded || flyout.XamlRoot is not { } root) return;
            e.Cancel = true;
            if (fading) return;
            fading = IsFading = true;
            FadeOut(root, () =>
            {
                fading = IsFading = false;
                faded = true;
                flyout.Hide(); // raises Closing again, synchronously
                faded = false;
            });
        };
    }

    private static void FadeOut(XamlRoot root, Action close)
    {
        var menus = VisualTreeHelper.GetOpenPopupsForXamlRoot(root)
            .Select(popup => popup.Child).OfType<MenuFlyoutPresenter>().ToList();
        if (menus.Count == 0)
        {
            close();
            return;
        }

        var storyboard = new Storyboard();
        foreach (var menu in menus)
        {
            var fade = new DoubleAnimation { To = 0, Duration = FadeDuration, EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseIn } };
            Storyboard.SetTarget(fade, menu);
            Storyboard.SetTargetProperty(fade, nameof(UIElement.Opacity));
            storyboard.Children.Add(fade);
        }
        storyboard.Completed += (_, _) =>
        {
            close();
            storyboard.Stop(); // back to opaque for the next open; the popups are already shut
        };
        storyboard.Begin();
    }
}
