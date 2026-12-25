// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using BlueGuard.Core.Protection;
using BlueGuard.Resources;
using BlueGuard.Views;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media.Imaging;

namespace BlueGuard.Tray;

internal sealed class TrayService : IDisposable
{
    // SecondWindow ignores MenuFlyoutPresenterStyle, so width has to be set per item.
    private const double MenuItemMinWidth = 220;

    // Headphones with the badge the Wi-Fi-off glyph (EB5E) has, on the same 20px grid; the font has no such icon.
    private const string HeadphonesOff =
        "M18.68,8.9 A8.75,8.75 0 0 0 1.25,10 V15.69 A3.06,3.06 0 0 0 4.31,18.75 H6.88 A.62,.62 0 0 0 7.5,18.13 V11.87 A.62,.62 0 0 0 6.88,11.25 H2.5 V10 A7.5,7.5 0 0 1 17.42,8.9 Z " +
        "M6.25,12.5 H2.5 V15.62 A1.88,1.88 0 0 0 4.38,17.5 H6.25 Z " +
        "M8.75,14.375 A5.625,5.625 0 0 1 20,14.375 A5.625,5.625 0 0 1 8.75,14.375 Z " +
        "M14.375,15.32 L12.35,17.35 A.67,.67 0 0 1 11.4,16.4 L13.43,14.375 L11.4,12.35 A.67,.67 0 0 1 12.35,11.4 L14.375,13.43 " +
        "L16.4,11.4 A.67,.67 0 0 1 17.35,12.35 L15.32,14.375 L17.35,16.4 A.67,.67 0 0 1 16.4,17.35 Z";

    private readonly TaskbarIcon _icon;

    // Pause offers the same lengths as the window; once anything is paused it becomes Resume.
    private readonly MenuFlyoutSubItem _pause = new()
    {
        Text = Strings.SettingsPauseButton,
        Icon = new FontIcon { Glyph = "\uF8AE" },
        MinWidth = MenuItemMinWidth,
    };
    private readonly MenuFlyoutItem _resume = new()
    {
        Text = Strings.TrayMenuResume,
        // The accent play icon marks it as the thing to do while paused; ThemeResource keeps it right across themes.
        Icon = (IconElement)XamlReader.Load("""
            <FontIcon xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Glyph="&#xF5B0;"
                      Foreground="{ThemeResource AccentTextFillColorPrimaryBrush}" />
            """),
        MinWidth = MenuItemMinWidth,
    };
    private readonly MenuFlyoutSeparator _pauseSeparator = Separator();

    private readonly MenuFlyoutSubItem _devices = new()
    {
        Text = Strings.SectionDevices,
        Icon = new FontIcon { Glyph = "\uE772" },
        MinWidth = MenuItemMinWidth,
    };
    private readonly Dictionary<string, MenuToggle> _deviceToggles = [];
    private string _deviceKeys = "";

    private string? _statusIcon;

    public MenuToggle Protection { get; }
    public MenuToggle Bluetooth { get; }
    public MenuToggle WiFi { get; }
    public MenuToggle Startup { get; }
    public MenuToggle KeepOpen { get; }

    public event EventHandler<TimeSpan>? PauseRequested;
    public event EventHandler? ResumeRequested;
    public event EventHandler? ToggleProtectionRequested;
    public event EventHandler<string>? DeviceToggled;
    public event EventHandler? Opened;
    public event EventHandler? SettingsRequested;
    public event EventHandler? ExitRequested;

    public TrayService()
    {
        Protection = new MenuToggle(Strings.TrayMenuProtection, MenuItemMinWidth, Glyph("\uEA18"));
        Bluetooth = new MenuToggle(Strings.RadioBluetooth, MenuItemMinWidth, Glyph("\uE7F6"),
            // Drawn paths mirror in a right-to-left menu; glyphs, and so the Wi-Fi icon, don't.
            (IconElement)XamlReader.Load($"""<PathIcon xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" FlowDirection="LeftToRight" Data="{HeadphonesOff}" />"""));
        WiFi = new MenuToggle(Strings.RadioWiFi, MenuItemMinWidth, Glyph("\uE701"), Glyph("\uEB5E"));
        Startup = new MenuToggle(Strings.TrayMenuStartup, MenuItemMinWidth, Glyph("\uE7E8"));
        KeepOpen = new MenuToggle(Strings.TrayMenuReopenAfterToggle, MenuItemMinWidth, Glyph("\uE718"), Glyph("\uE77A"));

        foreach (var (duration, text) in SettingsWindow.PauseOptions)
        {
            var option = new MenuFlyoutItem { Text = text() };
            option.Click += (_, _) => PauseRequested?.Invoke(this, duration);
            _pause.Items.Add(option);
        }
        _resume.Click += (_, _) => ResumeRequested?.Invoke(this, EventArgs.Empty);

        // Items that open a window or exit close the menu even when toggles keep it open.
        var openSettings = Item("\uE8A7", Strings.TrayMenuOpenSettings);
        openSettings.Click += (_, _) =>
        {
            _icon!.CloseContextMenu();
            SettingsRequested?.Invoke(this, EventArgs.Empty);
        };
        var settings = new MenuFlyoutSubItem
        {
            Text = Strings.TrayMenuSettings,
            Icon = new FontIcon { Glyph = "\uE713" },
            MinWidth = MenuItemMinWidth,
            Items = { Startup.Item, KeepOpen.Item, Separator(), openSettings },
        };
        // Toggles never close the menu on their own (see MenuToggle), so it's closed here unless it should stay.
        foreach (var toggle in new[] { Protection, Bluetooth, WiFi, Startup, KeepOpen })
            toggle.Toggled += (_, _) =>
            {
                if (!KeepOpen.IsChecked) _icon!.CloseContextMenu();
            };

        var exit = Item("\uE7E8", Strings.TrayMenuExit);
        exit.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        var flyout = new MenuFlyout
        {
            Items =
            {
                // Pause or resume first, then what's protected (each with its status), the devices, how the app behaves, the way out.
                _pause, _resume, _pauseSeparator,
                Protection.Item, Bluetooth.Item, WiFi.Item, Separator(),
                _devices, settings, exit,
            },
        };

        SetFlowDirection(flyout.Items);
        MenuFade.Attach(_pause);
        MenuFade.Attach(settings);

        _icon = new TaskbarIcon
        {
            ToolTipText = Strings.AppName,
            NoLeftClickDelay = true,
            MenuActivation = PopupActivationMode.RightClick,
            LeftClickCommand = Command(() => SettingsRequested?.Invoke(this, EventArgs.Empty)),
            ContextMenuMode = ContextMenuMode.SecondWindow,
            ContextFlyout = flyout,
            // Middle-click flips protection without opening the menu.
            MiddleClickCommand = Command(() => ToggleProtectionRequested?.Invoke(this, EventArgs.Empty)),
        };
        Protection.Item.Loaded += (_, _) =>
        {
            FadeOnClose();
            Opened?.Invoke(this, EventArgs.Empty);
        };
    }

    // SecondWindow has its own left-to-right root, so each item carries the direction itself.
    private static void SetFlowDirection(IEnumerable<MenuFlyoutItemBase> items)
    {
        foreach (var item in items)
        {
            item.FlowDirection = Strings.FlowDirection;
            if (item is MenuFlyoutSubItem sub) SetFlowDirection(sub.Items);
        }
    }

    private static readonly PropertyInfo? MenuFlyoutProperty =
        typeof(TaskbarIcon).GetProperty("ContextMenuFlyout", BindingFlags.NonPublic | BindingFlags.Instance);
    private MenuFlyout? _fadingMenu;

    // The tray menu lives in a private flyout in H.NotifyIcon's own window, rebuilt after display
    // changes; each new one gets the same close fade as the window's menus, and its window waits for it.
    // ponytail: a private member of 2.5.0-beta.1; if a later version renames it the menu just closes unfaded.
    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicProperties, typeof(TaskbarIcon))]
    private void FadeOnClose()
    {
        if (!_icon.IsCreated || MenuFlyoutProperty?.GetValue(_icon) is not MenuFlyout menu || menu == _fadingMenu || Protection.Item.XamlRoot is not { } root) return;
        _fadingMenu = menu;
        MenuFade.Attach(menu);
        MenuWindows.HoldHides(Win32Interop.GetWindowFromWindowId(root.ContentIslandEnvironment.AppWindowId), () => MenuFade.IsFading);
    }

    public void Create() => _icon.ForceCreate();

#if DEBUG
    // StoreCapture renders the menu's own items; that instance's icon is never created.
    internal MenuFlyout Menu => (MenuFlyout)_icon.ContextFlyout;
#endif

    private DispatcherQueueTimer? _rebuild;

    // H.NotifyIcon builds the menu's window once and keeps it. After monitors sleep, wake or change
    // resolution it can be left with the old display's scale and sizes, which opens the menu in the
    // wrong place; leaving and re-entering SecondWindow mode builds it afresh. A burst of changes
    // (several monitors waking) rebuilds once, after things settle.
    public void OnDisplayChanged(nint hostWindow)
    {
        if (_rebuild is null)
        {
            _rebuild = DispatcherQueue.GetForCurrentThread().CreateTimer();
            _rebuild.Interval = TimeSpan.FromSeconds(2);
            _rebuild.IsRepeating = false;
            _rebuild.Tick += (_, _) =>
            {
                var stale = MenuWindows.FindHidden(except: hostWindow);
                _icon.ContextMenuMode = ContextMenuMode.PopupMenu;
                _icon.ContextMenuMode = ContextMenuMode.SecondWindow;
                MenuWindows.Close(stale);
            };
        }
        _rebuild.Stop();
        _rebuild.Start();
    }

    public void Update(UiState state)
    {
        Protection.IsChecked = state.ProtectionOn;
        Bluetooth.IsChecked = state.Bluetooth.Enabled;
        WiFi.IsChecked = state.WiFi.Enabled;
        Bluetooth.IsEnabled = WiFi.IsEnabled = state.ProtectionOn;
        Startup.IsChecked = state.Startup;
        KeepOpen.IsChecked = state.ReopenAfterToggle;

        // A radio's status sits under its switch; "Protected" is what the switch already says.
        Bluetooth.Status = Detail(state.Bluetooth);
        WiFi.Status = Detail(state.WiFi);
        Protection.Hint = state.ProtectionShortcut is { Enabled: true, Available: true } shortcut ? shortcut.Keys : "";

        var guarded = state.Radios.Where(r => r.IsGuarded).ToList();
        IEnumerable<string> lines = guarded.Count == 0 ? [Strings.StatusOff] : guarded.Select(r => Strings.StatusLine(r.Name, r.Summary));
        _icon.ToolTipText = string.Join('\n', lines.Prepend(Strings.AppName));

        _pause.Visibility = guarded.Count > 0 && !state.AnyPaused ? Visibility.Visible : Visibility.Collapsed;
        _resume.Visibility = state.AnyPaused ? Visibility.Visible : Visibility.Collapsed;
        _pauseSeparator.Visibility = guarded.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        UpdateDevices(state.Devices);

        // CloseContextMenuOnItemClick (2.5.0-beta.1) replaces our old close-then-reopen hack —
        // false just cancels the close, so "stay open" needs no window handles or timing tricks.
        _icon.CloseContextMenuOnItemClick = !state.ReopenAfterToggle;

        // IconSource converts via System.Drawing.Icon — .ico only, no PNG.
        if (_statusIcon != state.StatusIcon)
        {
            _statusIcon = state.StatusIcon;
            _icon.IconSource = new BitmapImage(new Uri($"ms-appx:///Assets/Status/{_statusIcon}.ico"));
        }
    }

    private static string Detail(RadioUi radio) =>
        radio.Status is ProtectionStatus.Active or ProtectionStatus.Off ? "" : radio.Summary;

    // Audio devices get a switch that connects them; the rest are only shown.
    private void UpdateDevices(IReadOnlyList<DeviceUi> devices)
    {
        // The items are kept while the list stays the same, so an open menu doesn't change under the pointer.
        var keys = string.Join('\n', devices.Select(d => $"{d.Device.Id} {d.Device.Name} {d.Device.Kind} {d.Device.CanConnect}"));
        if (_deviceKeys != keys)
        {
            _deviceKeys = keys;
            _deviceToggles.Clear();
            while (_devices.Items.Count > 0) _devices.Items.RemoveAt(_devices.Items.Count - 1);
            foreach (var device in devices)
            {
                var id = device.Device.Id;
                var toggle = _deviceToggles[id] = new MenuToggle(device.Device.Name, MenuItemMinWidth, Glyph(device.Glyph), readOnly: !device.Device.CanConnect);
                toggle.Toggled += (_, _) =>
                {
                    DeviceToggled?.Invoke(this, id);
                    if (!KeepOpen.IsChecked) _icon.CloseContextMenu();
                };
                _devices.Items.Add(toggle.Item);
            }
            SetFlowDirection(_devices.Items);
            if (devices.Count > 0) MenuFade.Attach(_devices);
        }

        foreach (var device in devices)
        {
            var toggle = _deviceToggles[device.Device.Id];
            toggle.IsChecked = device.IsOn;
            toggle.Status = device.Progress;
            toggle.Hint = device.Battery;
        }
        _devices.Visibility = devices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static XamlUICommand Command(Action action)
    {
        var command = new XamlUICommand();
        command.ExecuteRequested += (_, _) => action();
        return command;
    }

    private static FontIcon Glyph(string glyph) => new() { Glyph = glyph };

    private static MenuFlyoutItem Item(string glyph, string text) => new()
    {
        Text = text,
        Icon = Glyph(glyph),
        MinWidth = MenuItemMinWidth,
    };

    // Without IsHitTestVisible = false, the separator's touch margin can eat clicks meant for the item above it.
    private static MenuFlyoutSeparator Separator() => new() { IsHitTestVisible = false };

    public void Dispose() => _icon.Dispose();
}
