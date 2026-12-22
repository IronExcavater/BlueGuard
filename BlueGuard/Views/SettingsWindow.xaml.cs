// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Core.Protection;
using BlueGuard.Resources;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;

namespace BlueGuard.Views;

public sealed partial class SettingsWindow : Window
{
    private const double WindowWidth = 420;

    // Shared with the tray's Pause submenu.
    internal static readonly (TimeSpan Duration, Func<string> Text)[] PauseOptions =
    [
        (TimeSpan.FromMinutes(15), () => Strings.PauseFor15Minutes),
        (TimeSpan.FromHours(1), () => Strings.PauseFor1Hour),
        (TimeSpan.FromHours(4), () => Strings.PauseFor4Hours),
        (Timeout.InfiniteTimeSpan, () => Strings.PauseUntilResumed),
    ];

    private readonly RadioRow _bluetooth, _wifi;
    private readonly ToggleSwitch _airplaneSwitch = Switch();
    private readonly ToggleSwitch _notifySwitch = Switch();
    private readonly ToggleSwitch _startupSwitch = Switch();
    private readonly ToggleSwitch _reopenSwitch = Switch();
    private readonly ToggleSwitch _hotkeySwitch = Switch();
    private readonly Button _shortcutButton = new();
    private bool _recording;
    private readonly ToggleSwitch _energySaverSwitch = Switch();
    private readonly Row _hotkeyRow;

    private string? _statusIcon;
    private string _overlayText = "";
    private bool _syncing;

    internal event EventHandler<bool>? ProtectionToggled;
    internal event EventHandler<(RadioType Radio, bool On)>? RadioToggled;
    internal event EventHandler<(RadioType Radio, TimeSpan Duration)>? PauseRequested;
    internal event EventHandler<RadioType>? ResumeRequested;
    internal event EventHandler<bool>? AirplaneToggled;
    internal event EventHandler<bool>? NotifyToggled;
    internal event EventHandler<bool>? StartupToggled;
    internal event EventHandler<bool>? ReopenToggled;
    internal event EventHandler<bool>? HotkeyToggled;
    internal event EventHandler<(int Modifiers, int Key)>? ShortcutChanged;
    internal event EventHandler<bool>? ShortcutRecording;
    internal event EventHandler<bool>? EnergySaverToggled;
    internal event EventHandler? ExitRequested;

    public SettingsWindow()
    {
        InitializeComponent();

        Title = TitleText.Text = Strings.AppName;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        SystemBackdrop = new MicaBackdrop();
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            // A small tray utility: no resizing, and no system caption buttons (see CloseButton).
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsResizable = false;
            presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        }
        RootGrid.Loaded += (_, _) => FitToContent(center: true);
        // An overlay set before the taskbar button exists is dropped, so it's applied again once shown.
        Activated += (_, _) => ApplyOverlay();
        ToolTipService.SetToolTip(CloseButton, Strings.CloseWindow);
        AutomationProperties.SetName(CloseButton, Strings.CloseWindow);
        BuildMoreMenu();

        // The master switch sits in the title bar; the radios below dim while it's off.
        ProtectionLabel.Text = Strings.TrayMenuProtection;
        AutomationProperties.SetName(ProtectionSwitch, Strings.TrayMenuProtection);
        ProtectionHeader.Text = Strings.SectionRadios;
        _bluetooth = AddRadio(RadioType.Bluetooth, "\uE7F6");
        _wifi = AddRadio(RadioType.WiFi, "\uE701");

        BehaviorHeader.Text = Strings.SectionBehavior;
        Add(BehaviorRows, "\uE709", _airplaneSwitch).Set(Strings.SettingsAirplaneHeader, Strings.SettingsAirplaneDescription);
        Add(BehaviorRows, "\uEC0A", _energySaverSwitch).Set(Strings.SettingsEnergySaverHeader, Strings.SettingsEnergySaverDescription);
        Add(BehaviorRows, "\uEA8F", _notifySwitch).Set(Strings.SettingsNotifyHeader, Strings.SettingsNotifyDescription);
        _hotkeyRow = Add(BehaviorRows, "\uE765", _shortcutButton, _hotkeySwitch);
        ToolTipService.SetToolTip(_shortcutButton, Strings.SettingsHotkeyChange);
        AutomationProperties.SetName(_shortcutButton, Strings.SettingsHotkeyChange);
        _shortcutButton.Click += (_, _) => SetRecording(true);
        _shortcutButton.LostFocus += (_, _) => SetRecording(false);
        _shortcutButton.PreviewKeyDown += OnShortcutKey;

        StartupHeader.Text = Strings.SectionStartup;
        Add(StartupRows, "\uE7E8", _startupSwitch).Set(Strings.TrayMenuStartup, Strings.SettingsStartupDescription);
        Add(StartupRows, "\uE718", _reopenSwitch).Set(Strings.TrayMenuReopenAfterToggle, Strings.SettingsReopenDescription);

        Wire(ProtectionSwitch, on => ProtectionToggled?.Invoke(this, on));
        Wire(_airplaneSwitch, on => AirplaneToggled?.Invoke(this, on));
        Wire(_notifySwitch, on => NotifyToggled?.Invoke(this, on));
        Wire(_startupSwitch, on => StartupToggled?.Invoke(this, on));
        Wire(_reopenSwitch, on => ReopenToggled?.Invoke(this, on));
        Wire(_hotkeySwitch, on => HotkeyToggled?.Invoke(this, on));
        Wire(_energySaverSwitch, on => EnergySaverToggled?.Invoke(this, on));
        SwitchClick.Attach(ProtectionSwitch);
    }


    internal void Update(UiState state)
    {
        _syncing = true;

        // The window's icon (title bar, Alt+Tab) mirrors the tray icon; the taskbar button shows the
        // package logo, so it gets the status as an overlay.
        if (_statusIcon != state.StatusIcon)
        {
            _statusIcon = state.StatusIcon;
            var ico = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Status", $"{_statusIcon}.ico");
            AppWindow.SetIcon(ico);
            ApplyOverlay();
            TitleIcon.Source = new BitmapImage(new Uri($"ms-appx:///Assets/Status/{_statusIcon}.png"))
            {
                DecodePixelType = DecodePixelType.Logical,
                DecodePixelWidth = 22,
            };
        }
        SubtitleText.Text = state.Subtitle;
        _overlayText = state.StatusIcon switch { "Active" => Strings.StatusProtected, "Off" => Strings.StatusOff, _ => state.Subtitle };

        ProtectionSwitch.IsOn = state.ProtectionOn;
        // What a click does (and its shortcut), then what protection means.
        var tip = state.ProtectionOn ? Strings.ProtectionTipOn : Strings.ProtectionTipOff;
        if (state.HotkeyEnabled && state.HotkeyAvailable) tip += $" ({state.Shortcut})";
        ToolTipService.SetToolTip(ProtectionSwitch, $"{tip}\n{Strings.ProtectionTipDetail}");
        _bluetooth.Update(state.Bluetooth, state.ProtectionOn);
        _wifi.Update(state.WiFi, state.ProtectionOn);
        _airplaneSwitch.IsOn = state.RespectAirplaneMode;
        _notifySwitch.IsOn = state.NotifyOnRestore;
        _startupSwitch.IsOn = state.Startup;
        _reopenSwitch.IsOn = state.ReopenAfterToggle;
        _hotkeySwitch.IsOn = state.HotkeyEnabled;
        _energySaverSwitch.IsOn = state.PauseOnEnergySaver;
        _shortcutButton.IsEnabled = state.HotkeyEnabled;
        if (!_recording) _shortcutButton.Content = state.Shortcut;
        _hotkeyRow.Set(Strings.SettingsHotkeyHeader, state.HotkeyAvailable
            ? Strings.SettingsHotkeyDescription : Strings.SettingsHotkeyInUse(state.Shortcut));

        _syncing = false;
        if (RootGrid.IsLoaded) FitToContent(center: false);
    }

#if DEBUG
    // Store screenshots: renders the window's real XAML at 3x, so captures stay sharp on any display.
    internal async Task CaptureAsync(global::Windows.Storage.StorageFolder folder, string name, UiState state, ElementTheme theme)
    {
        // Theme resources are only re-read on a theme change, so the opposite theme is applied first.
        RootGrid.RequestedTheme = theme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
        RootGrid.RequestedTheme = theme;
        // Mica isn't part of the render; its base colours stand in so text stays readable.
        RootGrid.Background = new SolidColorBrush(theme == ElementTheme.Dark
            ? global::Windows.UI.Color.FromArgb(255, 32, 32, 32) : global::Windows.UI.Color.FromArgb(255, 243, 243, 243));
        Update(state);
        RootGrid.RasterizationScale = 3; // re-rasterises text and vectors at 3x rather than upscaling pixels
        await Task.Delay(800);
        // The capture window is rarely the foreground one; the title bar shouldn't render as inactive.
        foreach (var visualState in new[] { "LeftHeaderVisible", "RightHeaderVisible" })
            VisualStateManager.GoToState(AppTitleBar, visualState, false);

        await SaveAsync(folder, name, RootGrid);
        RootGrid.RasterizationScale = RootGrid.XamlRoot.RasterizationScale;
    }

    // Store screenshots: the tray's own menu items in a real MenuFlyoutPresenter (an open menu is a
    // popup, which can't be rendered to a bitmap). The items are borrowed and handed back afterwards.
    // Highlight shows a submenu item as open.
    internal async Task CaptureMenuAsync(global::Windows.Storage.StorageFolder folder, string name,
        IList<MenuFlyoutItemBase> items, ElementTheme theme, Control? highlight = null)
    {
        var borrowed = items.ToList();
        while (items.Count > 0) items.RemoveAt(items.Count - 1);
        // The presenter lays out icon and toggle columns when it's given its items as an ItemsSource.
        var owner = new MenuFlyout();
        foreach (var item in borrowed) owner.Items.Add(item);
        var presenter = new MenuFlyoutPresenter
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            // Acrylic isn't part of a render; the menu's solid fallback colour stands in.
            Background = new SolidColorBrush(theme == ElementTheme.Dark
                ? global::Windows.UI.Color.FromArgb(255, 44, 44, 44) : global::Windows.UI.Color.FromArgb(255, 249, 249, 249)),
            RequestedTheme = theme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark,
            ItemsSource = owner.Items,
        };
        Grid.SetRowSpan(presenter, 2);
        RootGrid.Children.Add(presenter);
        presenter.RequestedTheme = theme; // theme resources are only re-read on a change
        presenter.RasterizationScale = 3;
        await Task.Delay(800);
        if (highlight is not null) VisualStateManager.GoToState(highlight, "SubMenuOpened", false);
        await Task.Delay(300);

        await SaveAsync(folder, name, presenter);
        RootGrid.Children.Remove(presenter);
        presenter.ItemsSource = null;
        while (owner.Items.Count > 0) owner.Items.RemoveAt(owner.Items.Count - 1);
        foreach (var item in borrowed) items.Add(item);
    }

    private static async Task SaveAsync(global::Windows.Storage.StorageFolder folder, string name, FrameworkElement element)
    {
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(element, (int)(element.ActualWidth * 3), 0);
        var pixels = await bitmap.GetPixelsAsync();

        var file = await folder.CreateFileAsync($"{name}.png", global::Windows.Storage.CreationCollisionOption.ReplaceExisting);
        using var stream = await file.OpenAsync(global::Windows.Storage.FileAccessMode.ReadWrite);
        var encoder = await global::Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(
            global::Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(global::Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
            global::Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
            (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96,
            System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(pixels));
        await encoder.FlushAsync();
    }
#endif

    private void ApplyOverlay()
    {
        if (_statusIcon is null) return;
        TaskbarOverlay.Set(Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id),
            System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Status", $"{_statusIcon}Overlay.ico"), _overlayText);
    }

    private void OnEscape(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Close();

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    // Links that don't earn a row of their own.
    private void BuildMoreMenu()
    {
        ToolTipService.SetToolTip(MoreButton, Strings.MoreOptions);

        AutomationProperties.SetName(MoreButton, Strings.MoreOptions);

        MenuFlyoutItem Link(string glyph, string text, string uri)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            item.Click += async (_, _) => await Launcher.LaunchUriAsync(new Uri(uri));
            return item;
        }

        var exit = new MenuFlyoutItem { Text = Strings.TrayMenuExit, Icon = new FontIcon { Glyph = "\uE7E8" } };
        exit.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        var v = Package.Current.Id.Version;
        var version = new MenuFlyoutItem
        {
            Text = Strings.AboutVersion($"{v.Major}.{v.Minor}.{v.Build}"),
            Icon = new FontIcon { Glyph = "\uE946" },
            IsEnabled = false,
        };

        foreach (var item in new MenuFlyoutItemBase[]
        {
            Link("\uE7F6", Strings.OpenBluetoothSettings, "ms-settings:bluetooth"),
            Link("\uE701", Strings.OpenWiFiSettings, "ms-settings:network-wifi"),
            new MenuFlyoutSeparator(),
            Link("\uE943", Strings.AboutSourceCode, "https://github.com/IronExcavater/BlueGuard"),
            Link("\uEBE8", Strings.AboutReportIssue, "https://github.com/IronExcavater/BlueGuard/issues"),
            version,
            new MenuFlyoutSeparator(),
            exit,
        })
            MoreMenu.Items.Add(item);
        MenuFade.Attach(MoreMenu);
    }

    private void SetRecording(bool recording)
    {
        if (_recording == recording) return;
        _recording = recording;
        if (recording) _shortcutButton.Content = Strings.SettingsHotkeyRecording;
        ShortcutRecording?.Invoke(this, recording); // the app re-syncs, which puts the keys back
    }

    // Taken in PreviewKeyDown, ahead of the window's Esc-to-close accelerator and the button's own Enter/Space.
    private void OnShortcutKey(object sender, KeyRoutedEventArgs e)
    {
        if (!_recording) return;
        e.Handled = true;
        if (e.Key == VirtualKey.Escape)
        {
            SetRecording(false);
            return;
        }
        if (e.Key is VirtualKey.Control or VirtualKey.Menu or VirtualKey.Shift or VirtualKey.LeftControl or VirtualKey.RightControl
            or VirtualKey.LeftMenu or VirtualKey.RightMenu or VirtualKey.LeftShift or VirtualKey.RightShift
            or VirtualKey.LeftWindows or VirtualKey.RightWindows)
            return; // still waiting for the key itself

        static bool Down(VirtualKey key) =>
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(global::Windows.UI.Core.CoreVirtualKeyStates.Down);
        var modifiers = (Down(VirtualKey.Control) ? Tray.GlobalHotkey.Control : 0)
            | (Down(VirtualKey.Menu) ? Tray.GlobalHotkey.Alt : 0)
            | (Down(VirtualKey.Shift) ? Tray.GlobalHotkey.Shift : 0);
        // Ctrl or Alt is required, so a plain letter can't take over typing everywhere.
        if ((modifiers & (Tray.GlobalHotkey.Control | Tray.GlobalHotkey.Alt)) == 0) return;

        _recording = false;
        ShortcutChanged?.Invoke(this, (modifiers, (int)e.Key));
        ShortcutRecording?.Invoke(this, false);
    }

    // The window is exactly as tall as its content, which changes as descriptions change.
    private void FitToContent(bool center)
    {
        RootGrid.Measure(new Size(WindowWidth, double.PositiveInfinity));
        var scale = RootGrid.XamlRoot.RasterizationScale;
        // ResizeClient would add a caption height the extended title bar doesn't have; the outer size
        // plus the frame's real thickness gives the exact client area.
        var frame = new SizeInt32(AppWindow.Size.Width - AppWindow.ClientSize.Width, AppWindow.Size.Height - AppWindow.ClientSize.Height);
        AppWindow.Resize(new SizeInt32((int)(WindowWidth * scale) + frame.Width,
            (int)Math.Ceiling(RootGrid.DesiredSize.Height * scale) + frame.Height));

        if (!center) return;
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        AppWindow.Move(new PointInt32(work.X + (work.Width - AppWindow.Size.Width) / 2, work.Y + (work.Height - AppWindow.Size.Height) / 2));
    }

    // A radio: its switch, a pause/resume button beside it, and a badge on the icon for its status.
    private RadioRow AddRadio(RadioType radio, string glyph)
    {
        var toggle = Switch();
        var pause = new Button { Style = Style("IconButton"), Content = new FontIcon { Glyph = "\uF8AE", FontSize = 14 } };
        var privacy = new HyperlinkButton { Content = Strings.SettingsOpenPrivacySettings, NavigateUri = new Uri("ms-settings:privacy-radios") };
        // The same badges the taskbar button shows, so status reads the same everywhere.
        var badge = new Image { Width = 14, Height = 14, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -6, -6) };

        var row = new RadioRow(AddRow(ProtectionRows, glyph, badge, privacy, pause, toggle), toggle, pause, privacy, badge);

        Wire(toggle, on => RadioToggled?.Invoke(this, (radio, on)));

        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        foreach (var (duration, text) in PauseOptions)
        {
            var item = new MenuFlyoutItem { Text = text() };
            item.Click += (_, _) => PauseRequested?.Invoke(this, (radio, duration));
            menu.Items.Add(item);
        }
        MenuFade.Attach(menu);
        pause.Click += (_, _) =>
        {
            if (row.Paused) ResumeRequested?.Invoke(this, radio);
            else menu.ShowAt(pause);
        };
        return row;
    }

    // A list row: icon, title, optional description, controls on the right.
    // Every row but the first draws the divider above it.
    private Row Add(StackPanel list, string glyph, params FrameworkElement[] actions) => AddRow(list, glyph, null, actions);

    private Row AddRow(StackPanel list, string glyph, Image? badge, params FrameworkElement[] actions)
    {
        var icon = new Grid { Width = 20, VerticalAlignment = VerticalAlignment.Center, Children = { new FontIcon { Glyph = glyph, Style = Style("RowIcon") } } };
        if (badge is not null) icon.Children.Add(badge);

        var title = new TextBlock { Style = Style("BodyTextBlockStyle"), TextWrapping = TextWrapping.Wrap };
        var description = new TextBlock { Style = Style("RowDescription") };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { title, description } };
        Grid.SetColumn(text, 1);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (var action in actions)
        {
            action.VerticalAlignment = VerticalAlignment.Center;
            buttons.Children.Add(action);
        }
        Grid.SetColumn(buttons, 2);

        var content = new Grid
        {
            MinHeight = 60,
            Padding = new Thickness(16, 10, 16, 10),
            ColumnSpacing = 16,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { icon, text, buttons },
        };
        list.Children.Add(new Border
        {
            Style = Style("RowDivider"),
            BorderThickness = new Thickness(0, list.Children.Count == 0 ? 0 : 1, 0, 0),
            Child = content,
        });
        return new Row(content, title, description, actions);
    }

    // Local styles first, then the platform's (BodyTextBlockStyle, InfoBadge styles).
    private Style Style(string key) =>
        (Style)(RootGrid.Resources.TryGetValue(key, out var local) ? local : Application.Current.Resources[key]);

    // ToggleSwitch keeps a 12px gap and a column for On/Off text; this sits it flush right.
    private static ToggleSwitch Switch()
    {
        var toggle = new ToggleSwitch
        {
            OnContent = "",
            OffContent = "",
            MinWidth = 0,
            Width = 52,
            Margin = new Thickness(0, 0, -12, 0),
        };
        SwitchClick.Attach(toggle);
        return toggle;
    }

    private static Visibility ShowIf(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    // ToggleSwitch.Toggled also fires for programmatic IsOn changes; Update must not echo back.
    private void Wire(ToggleSwitch toggle, Action<bool> handler) =>
        toggle.Toggled += (_, _) =>
        {
            if (!_syncing) handler(toggle.IsOn);
        };

    private sealed record Row(Grid Content, TextBlock Title, TextBlock Description, FrameworkElement[] Actions)
    {
        public void Set(string title, string? description)
        {
            Title.Text = title;
            Description.Text = description ?? "";
            Description.Visibility = ShowIf(description is not null);
            foreach (var toggle in Actions.OfType<ToggleSwitch>())
                AutomationProperties.SetName(toggle, title);
        }
    }

    private sealed class RadioRow(Row row, ToggleSwitch toggle, Button pause, HyperlinkButton privacy, Image badge)
    {
        private string? _badgeName;

        public bool Paused { get; private set; }

        public void Update(RadioUi radio, bool protectionOn)
        {
            toggle.IsOn = radio.Enabled;
            toggle.IsEnabled = protectionOn;
            row.Content.Opacity = protectionOn ? 1 : 0.5;
            Paused = radio.PausedUntil is not null;

            // The description adds what the title and badge can't: what it does, until when, or what's wrong.
            var (description, badgeName) = radio.Status switch
            {
                ProtectionStatus.Active => (Strings.SettingsRadioDescription(radio.Name), "Active"),
                ProtectionStatus.Paused => (radio.Summary, "Paused"),
                ProtectionStatus.NoAdapter => (Strings.SettingsNoAdapterDescription, "Alert"),
                ProtectionStatus.AccessDenied => (Strings.SettingsAccessDeniedDescription, "Alert"),
                _ => (Strings.SettingsRadioDescription(radio.Name), "Off"),
            };
            row.Set(radio.Name, description);

            if (badgeName != _badgeName)
                badge.Source = new BitmapImage(new Uri($"ms-appx:///Assets/Status/{badgeName}Overlay.png"))
                {
                    DecodePixelType = DecodePixelType.Logical,
                    DecodePixelWidth = 14,
                };
            _badgeName = badgeName;

            privacy.Visibility = ShowIf(radio.Status == ProtectionStatus.AccessDenied);
            pause.Visibility = ShowIf(radio.Status == ProtectionStatus.Active || Paused);
            ((FontIcon)pause.Content).Glyph = Paused ? "\uF5B0" : "\uF8AE";
            var tip = Paused ? Strings.SettingsResumeRadio(radio.Name) : Strings.SettingsPauseRadio(radio.Name);
            ToolTipService.SetToolTip(pause, tip);
            AutomationProperties.SetName(pause, tip);
        }
    }
}
