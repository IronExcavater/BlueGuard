// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Numerics;
using BlueGuard.Tray;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace BlueGuard.Views;

// WinUI menus animate open but vanish on close. This fades them out, submenus included.
internal static class MenuFade
{
    private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(100);

    // A menu's acrylic belongs to its popup and can't fade: it would go at once and leave bare text. This
    // solid stand-in fades with the menu.
    private const string BackingXaml = """
        <Border xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" IsHitTestVisible="False" Opacity="0"
                Background="{ThemeResource SolidBackgroundFillColorTertiaryBrush}" />
        """;

    private static MenuFlyoutPresenter? _open; // the last submenu opened, and its window
    private static nint _submenu;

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

    // A submenu also closes on its own, when the pointer moves to another item, and nothing can hold that
    // close; XAML keeps its popup up for a hide animation instead. The acrylic goes a frame before that
    // starts, so a submenu shows its stand-in all along.
    public static void Attach(MenuFlyoutSubItem submenu)
    {
        submenu.Items[0].Loaded += (sender, _) =>
        {
            var parent = (DependencyObject)sender;
            while (parent is not (null or MenuFlyoutPresenter)) parent = VisualTreeHelper.GetParent(parent);
            if (parent is not MenuFlyoutPresenter menu) return;

            // Never the presenter itself: an element whose visual was handed out drops out of hit tests, and
            // XAML, no longer finding the pointer over the submenu, closes it under the mouse.
            if (Frame(menu) is not { } frame) return;
            var visual = ElementCompositionPreview.GetElementVisual(frame);
            visual.StopAnimation(nameof(Visual.Opacity));
            visual.Opacity = 1; // the last hide animation left it transparent

            var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
            fade.Target = nameof(Visual.Opacity);
            fade.Duration = FadeDuration;
            fade.InsertKeyFrame(1, 0, visual.Compositor.CreateCubicBezierEasingFunction(new Vector2(0.5f, 0), new Vector2(1, 1)));
            ElementCompositionPreview.SetImplicitHideAnimation(frame, fade);
            Backing(menu)?.Opacity = 1;

            // The first opening loads it twice; swapping twice would undo it.
            if (_open == menu) return;
            _open = menu;
            CompositionTarget.Rendering += OnOpened;
        };
    }

    // Moving from one submenu to the next opens the new one over the old one's fade, which hides it, so the
    // old one goes in front. A new menu's window has its place by the first frame, not when it loads.
    private static void OnOpened(object? sender, object e)
    {
        CompositionTarget.Rendering -= OnOpened;
        var window = MenuWindows.FrontMenu();
        if (_submenu != window) MenuWindows.BringToFront(_submenu);
        _submenu = window;
    }

    private static void FadeOut(XamlRoot root, Action close)
    {
        var popups = VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Where(p => p.Child is MenuFlyoutPresenter).ToList();
        if (popups.Count == 0)
        {
            close();
            return;
        }

        var storyboard = new Storyboard();
        Action dropAcrylic = () => { }, restore = () => { };
        foreach (var popup in popups)
        {
            var menu = (MenuFlyoutPresenter)popup.Child;
            // Faded here with the rest, so its own fade (see Attach) would only show it again.
            if (Frame(menu) is { } frame) ElementCompositionPreview.SetImplicitHideAnimation(frame, null);

            var (backing, acrylic) = (Backing(menu), popup.SystemBackdrop);
            var opacity = backing?.Opacity ?? 0;
            backing?.Opacity = 1;
            dropAcrylic += () => popup.SystemBackdrop = null;
            restore += () =>
            {
                backing?.Opacity = opacity;
                popup.SystemBackdrop = acrylic;
            };

            var fade = new DoubleAnimation { To = 0, Duration = FadeDuration, EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseIn } };
            Storyboard.SetTarget(fade, menu);
            Storyboard.SetTargetProperty(fade, nameof(UIElement.Opacity));
            storyboard.Children.Add(fade);
        }

        // The stand-in has to be on screen before the acrylic goes, or the menu flashes see-through.
        var timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        timer.Interval = FadeDuration / 3;
        timer.IsRepeating = false;
        timer.Tick += (_, _) => dropAcrylic();
        storyboard.Completed += (_, _) =>
        {
            timer.Stop();
            close();
            storyboard.Stop(); // back to opaque for the next open; the popups are already shut
            restore();
        };
        storyboard.Begin();
        timer.Start();
    }

    private static Border? Frame(MenuFlyoutPresenter menu) =>
        VisualTreeHelper.GetChildrenCount(menu) == 0 ? null : VisualTreeHelper.GetChild(menu, 0) as Border;

    // The menu's stand-in background, added behind its content the first time.
    private static Border? Backing(MenuFlyoutPresenter menu)
    {
        if (Frame(menu) is not { } frame) return null;
        if (frame.Child is Grid { Tag: Border added }) return added;

        var backing = (Border)XamlReader.Load(BackingXaml);
        backing.CornerRadius = frame.CornerRadius;
        var content = frame.Child;
        frame.Child = null;
        frame.Child = new Grid { Tag = backing, Children = { backing, content } };
        return backing;
    }
}
