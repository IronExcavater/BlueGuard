// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Text.RegularExpressions;
using BlueGuard.Core.Protection;
using BlueGuard.Core.Settings;
using BlueGuard.Devices;
using BlueGuard.Resources;
using BlueGuard.Tray;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;
using Windows.UI.ViewManagement;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace BlueGuard.Views;

internal enum DeviceCommand { Toggle, UseForSound, KeepAwake, BlockMicrophone, DisconnectOnLock, ReconnectOnUnlock }

public sealed partial class SettingsWindow : Window
{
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
    private readonly ToggleSwitch _energySaverSwitch = Switch();
    private readonly ShortcutRow _protectionKeys, _headphonesKeys;
    private ShortcutRow? _recording;

    private readonly Dictionary<string, DeviceTile> _tiles = [];
    private string _tileKeys = "";
    private int _tileColumns = 2;
    private readonly List<(Row Row, FrameworkElement Control)> _wideControls = [];
    private bool _narrow, _dragging, _resized;
    private readonly UISettings _uiSettings = new(); // referenced, or its event would stop

    private string? _statusIcon;
    private string _overlayText = "";
    private bool _syncing;

    internal event EventHandler<bool>? ProtectionToggled;
    internal event EventHandler<(RadioType Radio, bool On)>? RadioToggled;
    internal event EventHandler<(RadioType Radio, TimeSpan Duration)>? PauseRequested;
    internal event EventHandler<RadioType>? ResumeRequested;
    internal event EventHandler<(string Id, DeviceCommand Command)>? DeviceCommanded;
    internal event EventHandler<bool>? AirplaneToggled;
    internal event EventHandler<bool>? NotifyToggled;
    internal event EventHandler<bool>? StartupToggled;
    internal event EventHandler<bool>? ReopenToggled;
    internal event EventHandler<(Shortcut Shortcut, bool On)>? ShortcutToggled;
    internal event EventHandler<(Shortcut Shortcut, int Modifiers, int Key)>? ShortcutChanged;
    internal event EventHandler<bool>? ShortcutRecording;
    internal event EventHandler<bool>? EnergySaverToggled;
    internal event EventHandler? NewsSeen;
    internal event EventHandler? ExitRequested;
    internal event EventHandler<(int Width, int Height)>? Resized;

    // The size the user dragged the window to, without its border and before display scaling; 0 is the window's own.
    internal (int Width, int Height) UserSize { get; set; }

    public SettingsWindow()
    {
        InitializeComponent();
        RootGrid.FlowDirection = Strings.FlowDirection;

        Title = TitleText.Text = Strings.AppName;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        SystemBackdrop = new MicaBackdrop();
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            // A small tray utility without system caption buttons (see CloseButton).
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        }
        WindowDrag.Attach(this, Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id));
        RootGrid.Loaded += (_, _) =>
        {
            FitToContent(center: true);
            // Dragged to a display with another scale, or the scale was changed.
            var scale = RootGrid.XamlRoot.RasterizationScale;
            RootGrid.XamlRoot.Changed += (root, _) =>
            {
                if (scale == root.RasterizationScale) return;
                scale = root.RasterizationScale;
                FitToContent(center: false);
            };
        };
        _uiSettings.TextScaleFactorChanged += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            if (RootGrid.IsLoaded) FitToContent(center: false);
        });
        // An overlay set before the taskbar button exists is dropped, so it's applied again once shown.
        Activated += (_, _) => ApplyOverlay();
        ToolTipService.SetToolTip(CloseButton, Strings.CloseWindow);
        AutomationProperties.SetName(CloseButton, Strings.CloseWindow);
        AutomationProperties.SetName(AppTitleBar, Strings.AppName);
        BuildMoreMenu();

        // The master switch sits in the title bar; the radios below dim while it's off.
        ProtectionLabel.Text = Strings.TrayMenuProtection;
        AutomationProperties.SetName(ProtectionSwitch, Strings.TrayMenuProtection);
        _bluetooth = AddRadio(RadioType.Bluetooth, "\uE7F6");
        _wifi = AddRadio(RadioType.WiFi, "\uE701");

        DevicesHeader.Text = Strings.SectionDevices;

        BehaviorHeader.Text = Strings.SectionBehavior;
        Add(BehaviorRows, "\uE709", _airplaneSwitch).Set(Strings.SettingsAirplaneHeader, Strings.SettingsAirplaneDescription);
        Add(BehaviorRows, "\uEC0A", _energySaverSwitch).Set(Strings.SettingsEnergySaverHeader, Strings.SettingsEnergySaverDescription);
        Add(BehaviorRows, "\uEA8F", _notifySwitch).Set(Strings.SettingsNotifyHeader, Strings.SettingsNotifyDescription);
        _protectionKeys = AddShortcut(Shortcut.Protection, "\uE765", Strings.SettingsHotkeyHeader, Strings.SettingsHotkeyDescription);
        _headphonesKeys = AddShortcut(Shortcut.Headphones, "\uE7F6", Strings.SettingsHeadphonesHotkeyHeader, Strings.SettingsHeadphonesHotkeyDescription);

        StartupHeader.Text = Strings.SectionStartup;
        Add(StartupRows, "\uE7E8", _startupSwitch).Set(Strings.TrayMenuStartup, Strings.SettingsStartupDescription);
        Add(StartupRows, "\uE718", _reopenSwitch).Set(Strings.TrayMenuReopenAfterToggle, Strings.SettingsReopenDescription);

        Wire(ProtectionSwitch, on => ProtectionToggled?.Invoke(this, on));
        Wire(_airplaneSwitch, on => AirplaneToggled?.Invoke(this, on));
        Wire(_notifySwitch, on => NotifyToggled?.Invoke(this, on));
        Wire(_startupSwitch, on => StartupToggled?.Invoke(this, on));
        Wire(_reopenSwitch, on => ReopenToggled?.Invoke(this, on));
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
        var tip = Strings.ProtectionTip;
        if (state.ProtectionShortcut is { Enabled: true, Available: true } shortcut) tip += $" ({shortcut.Keys})";
        ToolTipService.SetToolTip(ProtectionSwitch, tip);
        _bluetooth.Update(state.Bluetooth, state.ProtectionOn);
        _wifi.Update(state.WiFi, state.ProtectionOn);
        UpdateDevices(state.Devices);
        NewsDot.Visibility = ShowIf(state.Updated);
        var more = state.Updated ? Strings.StatusLine(Strings.MoreOptions, Strings.AboutWhatsNew(App.Version)) : Strings.MoreOptions;
        ToolTipService.SetToolTip(MoreButton, more);
        AutomationProperties.SetName(MoreButton, more);
        _airplaneSwitch.IsOn = state.RespectAirplaneMode;
        _notifySwitch.IsOn = state.NotifyOnRestore;
        _startupSwitch.IsOn = state.Startup;
        _reopenSwitch.IsOn = state.ReopenAfterToggle;
        _energySaverSwitch.IsOn = state.PauseOnEnergySaver;
        _protectionKeys.Update(state.ProtectionShortcut, _recording == _protectionKeys);
        _headphonesKeys.Update(state.HeadphonesShortcut, _recording == _headphonesKeys);

        _syncing = false;
        if (RootGrid.IsLoaded) FitToContent(center: false);
    }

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
        MenuFlyoutItem Link(string glyph, string text, string uri)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            item.Click += async (_, _) => await Launcher.LaunchUriAsync(new Uri(uri));
            return item;
        }

        var exit = new MenuFlyoutItem { Text = Strings.TrayMenuExit, Icon = new FontIcon { Glyph = "\uE7E8" } };
        exit.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        foreach (var item in new MenuFlyoutItemBase[]
        {
            Link("\uE7F6", Strings.OpenBluetoothSettings, "ms-settings:bluetooth"),
            Link("\uE701", Strings.OpenWiFiSettings, "ms-settings:network-wifi"),
            new MenuFlyoutSeparator(),
            Link("\uE943", Strings.AboutSourceCode, "https://github.com/IronExcavater/BlueGuard"),
            Link("\uEBE8", Strings.AboutReportIssue, "https://github.com/IronExcavater/BlueGuard/issues"),
            // Every version's notes, newest first, for whoever skipped some.
            Link("\uE789", Strings.AboutWhatsNew(App.Version), "https://github.com/IronExcavater/BlueGuard/releases"),
            new MenuFlyoutSeparator(),
            exit,
        })
            MoreMenu.Items.Add(item);
        MoreMenu.Opened += (_, _) =>
        {
            if (NewsDot.Visibility == Visibility.Visible) NewsSeen?.Invoke(this, EventArgs.Empty);
        };
        MenuFade.Attach(MoreMenu);
    }

    // A shortcut: its keys on a button that records new ones, and its switch.
    private ShortcutRow AddShortcut(Shortcut shortcut, string glyph, string title, string description)
    {
        var (keys, toggle) = (new Button(), Switch());
        var row = new ShortcutRow(Add(BehaviorRows, glyph, keys, toggle), keys, toggle, title, description);
        ToolTipService.SetToolTip(keys, Strings.SettingsHotkeyChange);
        AutomationProperties.SetHelpText(keys, Strings.SettingsHotkeyChange);
        keys.Click += (_, _) => SetRecording(row);
        keys.LostFocus += (_, _) => SetRecording(null);
        keys.PreviewKeyDown += (_, e) => OnShortcutKey(shortcut, e);
        Wire(toggle, on => ShortcutToggled?.Invoke(this, (shortcut, on)));
        _wideControls.Add((row.Row, keys));
        return row;
    }

    private void SetRecording(ShortcutRow? row)
    {
        if (_recording == row) return;
        _recording = row;
        ShortcutRecording?.Invoke(this, row is not null); // the app re-syncs, which updates the button
    }

    // Taken in PreviewKeyDown, ahead of the window's Esc-to-close accelerator and the button's own Enter/Space.
    private void OnShortcutKey(Shortcut shortcut, KeyRoutedEventArgs e)
    {
        if (_recording is null) return;
        e.Handled = true;
        if (e.Key == VirtualKey.Escape)
        {
            SetRecording(null);
            return;
        }
        if (e.Key is VirtualKey.Control or VirtualKey.Menu or VirtualKey.Shift or VirtualKey.LeftControl or VirtualKey.RightControl
            or VirtualKey.LeftMenu or VirtualKey.RightMenu or VirtualKey.LeftShift or VirtualKey.RightShift
            or VirtualKey.LeftWindows or VirtualKey.RightWindows)
            return; // still waiting for the key itself

        static bool Down(VirtualKey key) =>
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(global::Windows.UI.Core.CoreVirtualKeyStates.Down);
        var modifiers = (Down(VirtualKey.Control) ? GlobalHotkey.Control : 0)
            | (Down(VirtualKey.Menu) ? GlobalHotkey.Alt : 0)
            | (Down(VirtualKey.Shift) ? GlobalHotkey.Shift : 0);
        // Ctrl or Alt is required, so a plain letter can't take over typing everywhere.
        if ((modifiers & (GlobalHotkey.Control | GlobalHotkey.Alt)) == 0) return;

        _recording = null;
        ShortcutChanged?.Invoke(this, (shortcut, modifiers, (int)e.Key));
        ShortcutRecording?.Invoke(this, false);
    }

    private double TextFactor => 1 + (_uiSettings.TextScaleFactor - 1) / 2;

    // What the window's border adds to its content. ResizeClient would also add a caption height the extended
    // title bar doesn't have.
    private SizeInt32 Frame => new(AppWindow.Size.Width - AppWindow.ClientSize.Width, AppWindow.Size.Height - AppWindow.ClientSize.Height);

    private RectInt32 WorkArea => DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;

    // The window is as wide as the user made it, or by default wider with larger text (Settings > Accessibility >
    // Text size). It's as tall as its content, which changes as descriptions and devices do, unless the user
    // made it shorter. Both stay within the screen.
    private void FitToContent(bool center)
    {
        if (_dragging) return;
        var (scale, frame, work) = (RootGrid.XamlRoot.RasterizationScale, Frame, WorkArea);
        var wanted = UserSize.Width > 0 ? UserSize.Width : WindowSizing.DefaultWidth * TextFactor;
        var width = Math.Min((int)Math.Round(wanted * scale) + frame.Width, work.Width);
        var content = LayOutFor(width);
        var height = UserSize.Height > 0 ? (int)Math.Round(UserSize.Height * scale) + frame.Height : content;
        height = Math.Min(Math.Min(height, content), work.Height);
        ShowScrollBar(height < content);
        AppWindow.Resize(new SizeInt32(width, height));

        var (position, size) = (AppWindow.Position, AppWindow.Size);
        if (center)
            AppWindow.Move(new PointInt32(work.X + (work.Width - size.Width) / 2, work.Y + (work.Height - size.Height) / 2));
        else if (position.Y >= work.Y && position.Y + size.Height > work.Y + work.Height)
            AppWindow.Move(new PointInt32(position.X, work.Y + work.Height - size.Height)); // grew past the bottom
    }

    // Arranges the content for a window this wide, and returns the window height that shows all of it.
    private int LayOutFor(int windowWidth)
    {
        var (scale, frame) = (RootGrid.XamlRoot.RasterizationScale, Frame);
        var width = (windowWidth - frame.Width) / scale;
        var units = width / TextFactor;
        SetTileColumns(WindowSizing.TileColumns(units));
        SetNarrow(units < WindowSizing.NarrowBelow);
        ProtectionLabel.Visibility = ShowIf(units >= WindowSizing.CompactBelow);

        RootGrid.Measure(new Size(width, double.PositiveInfinity));
        var height = (int)Math.Ceiling(RootGrid.DesiredSize.Height * scale) + frame.Height;
        // That was without a limit; the grid has to be laid out again within the window's.
        RootGrid.InvalidateMeasure();
        return height;
    }

    // Shown only when needed, or the bar would flash each time the content grows ahead of the window.
    private void ShowScrollBar(bool show) =>
        Scroller.VerticalScrollBarVisibility = show ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;

    private void SetNarrow(bool narrow)
    {
        if (_narrow == narrow) return;
        _narrow = narrow;
        SubtitleText.Visibility = ShowIf(!narrow);
        // Controls with text in them go under the row's own text.
        foreach (var (row, control) in _wideControls)
        {
            var (text, buttons) = ((StackPanel)row.Title.Parent, (StackPanel)row.Content.Children[^1]);
            ((StackPanel)control.Parent).Children.Remove(control);
            if (narrow) text.Children.Add(control);
            else buttons.Children.Insert(0, control);
            // A link's text is inset from its edge, and has to line up with the text above it.
            control.Margin = narrow ? new Thickness(control is HyperlinkButton ? -12 : 0, 6, 0, 0) : new Thickness(0);
        }
    }

    internal void OnDragStarted() => _dragging = true;

    internal void OnDragging(int edge, ref WindowRect rect)
    {
        _resized = true;
        var (scale, frame, work) = (RootGrid.XamlRoot.RasterizationScale, Frame, WorkArea);
        int Pixels(double units) => (int)Math.Round(units * TextFactor * scale) + frame.Width;
        var content = 0;
        (rect.Left, rect.Top, rect.Right, rect.Bottom) = WindowSizing.Drag((rect.Left, rect.Top, rect.Right, rect.Bottom), edge,
            Math.Min(Pixels(WindowSizing.MinWidth), work.Width), Math.Min(Pixels(WindowSizing.MaxWidth), work.Width),
            (int)(WindowSizing.MinHeight * scale), fitted: UserSize.Height == 0,
            width => Math.Min(content = LayOutFor(width), work.Height));
        ShowScrollBar(rect.Bottom - rect.Top < content);
    }

    internal void OnDragEnded()
    {
        _dragging = false;
        if (_resized)
        {
            _resized = false;
            var (scale, client) = (RootGrid.XamlRoot.RasterizationScale, AppWindow.ClientSize);
            var fits = AppWindow.Size.Height >= Math.Min(LayOutFor(AppWindow.Size.Width), WorkArea.Height);
            var width = client.Width / scale;
            // Near enough to its own size, the window goes back to it, and to following the text size and content.
            var usual = Math.Abs(width - WindowSizing.DefaultWidth * TextFactor) < 8;
            UserSize = (usual ? 0 : (int)Math.Round(width), fits ? 0 : (int)Math.Round(client.Height / scale));
            Resized?.Invoke(this, UserSize);
        }
        FitToContent(center: false);
    }

    // A radio: its switch, a pause/resume button beside it, and a badge on the icon for its status.
    private RadioRow AddRadio(RadioType radio, string glyph)
    {
        var toggle = Switch();
        var pause = new Button { Style = Style("IconButton"), Content = new FontIcon { Glyph = "\uF8AE", FontSize = 14, IsTextScaleFactorEnabled = false } };
        var privacy = new HyperlinkButton { Content = Strings.SettingsOpenPrivacySettings, NavigateUri = new Uri("ms-settings:privacy-radios") };
        // The same badges the taskbar button shows, so status reads the same everywhere.
        var badge = new Image { Width = 14, Height = 14, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -6, -6) };
        AutomationProperties.SetAccessibilityView(badge, AccessibilityView.Raw); // the row says the same in words

        var content = AddRow(ProtectionRows, glyph, badge, privacy, pause, toggle);
        var row = new RadioRow(content, toggle, pause, privacy, badge);
        _wideControls.Add((content, privacy));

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

    private void UpdateDevices(IReadOnlyList<DeviceUi> devices)
    {
        // The tiles are kept while the list stays the same, so focus and hover stay put.
        var keys = string.Join('\n', devices.Select(d => $"{d.Device.Id} {d.Device.Name} {d.Device.Kind} {d.Device.CanConnect}"));
        if (_tileKeys != keys)
        {
            _tileKeys = keys;
            _tiles.Clear();
            DevicesGrid.Children.Clear();
            foreach (var device in devices)
            {
                var id = device.Device.Id;
                var tile = _tiles[id] = new DeviceTile(device, Style, command => DeviceCommanded?.Invoke(this, (id, command)));
                DevicesGrid.Children.Add(tile.Root);
            }
            PlaceTiles();
        }
        foreach (var device in devices) _tiles[device.Device.Id].Update(device);
        DevicesSection.Visibility = ShowIf(devices.Count > 0);
    }

    private void SetTileColumns(int columns)
    {
        if (_tileColumns == columns) return;
        _tileColumns = columns;
        PlaceTiles();
    }

    private void PlaceTiles()
    {
        var columns = Math.Clamp(DevicesGrid.Children.Count, 1, _tileColumns);
        DevicesGrid.ColumnDefinitions.Clear();
        DevicesGrid.RowDefinitions.Clear();
        for (var i = 0; i < columns; i++) DevicesGrid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < DevicesGrid.Children.Count; i++)
        {
            if (i % columns == 0) DevicesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var tile = (FrameworkElement)DevicesGrid.Children[i];
            Grid.SetRow(tile, i / columns);
            Grid.SetColumn(tile, i % columns);
        }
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

    // XAML breaks Korean between any two syllables, where Korean readers expect whole words. A word joiner
    // (invisible) in front of each syllable that continues a word leaves only the spaces to break at. It also
    // keeps "Wi-Fi" in one piece.
    private static string KeepWords(string text) => Regex.Replace(text, @"(?<=\S)(?=[가-힣])|(?<=Wi-)(?=Fi)", "\u2060");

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
            Title.Text = KeepWords(title);
            Description.Text = KeepWords(description ?? "");
            // Narrator gets the plain text.
            AutomationProperties.SetName(Title, title);
            AutomationProperties.SetName(Description, description ?? "");
            Description.Visibility = ShowIf(description is not null);
            foreach (var toggle in Actions.OfType<ToggleSwitch>())
            {
                AutomationProperties.SetName(toggle, title);
                AutomationProperties.SetHelpText(toggle, description ?? "");
            }
        }
    }

    private sealed record ShortcutRow(Row Row, Button Keys, ToggleSwitch Toggle, string Title, string Description)
    {
        public void Update(ShortcutUi shortcut, bool recording)
        {
            Toggle.IsOn = Keys.IsEnabled = shortcut.Enabled;
            var keys = recording ? Strings.SettingsHotkeyRecording : shortcut.Keys;
            Keys.Content = keys;
            AutomationProperties.SetName(Keys, Strings.StatusLine(Title, keys));
            Row.Set(Title, shortcut.Available ? Description : Strings.SettingsHotkeyInUse(shortcut.Keys));
        }
    }

    // Icon in a battery ring, name, and state. A click connects or disconnects an audio device and opens
    // Windows' settings for any other; pointed at or focused, the tile says which. Audio devices also have a menu.
    private sealed class DeviceTile
    {
        private const double RingSize = 40, RingStroke = 3, MenuItemMinWidth = 220;

        private readonly Func<string, Style> _style;
        private readonly Button _button;
        private readonly Ellipse _track;
        private readonly Path _charge = new() { StrokeThickness = RingStroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        private readonly ProgressRing _busy = new() { Width = RingSize, Height = RingSize };
        private readonly FontIcon _icon;
        private readonly TextBlock _state = new();
        private readonly FontIcon _playing = new() { Glyph = "\uE767", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }; // sound comes from it
        private readonly MenuToggle _useForSound = new(Strings.DeviceUseForSound, MenuItemMinWidth, new FontIcon { Glyph = "\uE7F5" });
        private readonly MenuToggle _keepAwake = new(Strings.DeviceKeepAwake, MenuItemMinWidth, new FontIcon { Glyph = "\uEC32" });
        private readonly MenuToggle _blockMicrophone = new(Strings.DeviceBlockMicrophone, MenuItemMinWidth, new FontIcon { Glyph = "\uF781" });
        private readonly MenuToggle _reconnectOnUnlock = new(Strings.DeviceReconnectOnUnlock, MenuItemMinWidth, new FontIcon { Glyph = "\uE785" });
        private readonly MenuToggle _disconnectOnLock = new(Strings.DeviceDisconnectOnLock, MenuItemMinWidth, new FontIcon { Glyph = "\uE72E" });
        private DeviceUi _ui;
        private bool _hot;

        public Grid Root { get; }

        public DeviceTile(DeviceUi ui, Func<string, Style> style, Action<DeviceCommand> command)
        {
            (_ui, _style) = (ui, style);
            _track = new Ellipse { Style = style("BatteryTrack") };
            _icon = new FontIcon { Glyph = ui.Glyph, Style = style("RowIcon"), FontSize = 18 };
            var ring = new Grid
            {
                Width = RingSize,
                Height = RingSize,
                VerticalAlignment = VerticalAlignment.Center,
                FlowDirection = FlowDirection.LeftToRight, // clockwise in every language
                Children = { _track, _charge, _busy, _icon },
            };
            var name = new TextBlock { Text = ui.Device.Name, Style = style("BodyTextBlockStyle"), TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
            var state = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition() },
                Children = { _playing, _state },
            };
            Grid.SetColumn(_state, 1);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { name, state } };
            Grid.SetColumn(text, 1);
            _button = new Button
            {
                Style = style("DeviceTile"),
                VerticalAlignment = VerticalAlignment.Stretch,
                Content = new Grid
                {
                    Padding = new Thickness(12, 12, ui.Device.CanConnect ? 34 : 12, 12),
                    ColumnSpacing = 12,
                    ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
                    Children = { ring, text },
                },
            };
            _button.PointerEntered += (_, _) => SetHot(true);
            _button.PointerExited += (_, _) => SetHot(false);
            _button.GotFocus += (_, _) => SetHot(_button.FocusState == FocusState.Keyboard);
            _button.LostFocus += (_, _) => SetHot(false);
            Root = new Grid { Children = { _button } };

            if (!ui.Device.CanConnect)
            {
                _button.Click += (_, _) => Open(ui.SettingsPage);
                return;
            }
            _button.Click += (_, _) => command(DeviceCommand.Toggle);

            _useForSound.Toggled += (_, _) => command(DeviceCommand.UseForSound);
            _keepAwake.Toggled += (_, _) => command(DeviceCommand.KeepAwake);
            _disconnectOnLock.Toggled += (_, _) => command(DeviceCommand.DisconnectOnLock);
            _blockMicrophone.Toggled += (_, _) => command(DeviceCommand.BlockMicrophone);
            _reconnectOnUnlock.Toggled += (_, _) => command(DeviceCommand.ReconnectOnUnlock);
            ToolTipService.SetToolTip(_blockMicrophone.Item, Strings.DeviceBlockMicrophoneTip);
            AutomationProperties.SetHelpText(_blockMicrophone.Item, Strings.DeviceBlockMicrophoneTip);
            ToolTipService.SetToolTip(_keepAwake.Item, Strings.DeviceKeepAwakeTip);
            AutomationProperties.SetHelpText(_keepAwake.Item, Strings.DeviceKeepAwakeTip);
            var settings = new MenuFlyoutItem { Text = Strings.OpenSoundSettings, Icon = new FontIcon { Glyph = "\uE8A7" } };
            settings.Click += (_, _) => Open(ui.SettingsPage);
            var menu = new MenuFlyout
            {
                Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight,
                Items = { _useForSound.Item, _keepAwake.Item, _blockMicrophone.Item, _disconnectOnLock.Item, _reconnectOnUnlock.Item, new MenuFlyoutSeparator(), settings },
            };
            MenuFade.Attach(menu);
            var more = new Button
            {
                Style = style("IconButton"),
                Content = new FontIcon { Glyph = "\uE712", FontSize = 14, IsTextScaleFactorEnabled = false },
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 3, 0),
                Flyout = menu,
            };
            ToolTipService.SetToolTip(more, Strings.DeviceOptions(ui.Device.Name));
            AutomationProperties.SetName(more, Strings.DeviceOptions(ui.Device.Name));
            _button.ContextFlyout = menu;
            Root.Children.Add(more);
        }

        private static async void Open(string page) => await Launcher.LaunchUriAsync(new Uri(page));

        private void SetHot(bool hot)
        {
            _hot = hot;
            Update(_ui);
        }

        public void Update(DeviceUi ui)
        {
            var changed = _ui.Activity != ui.Activity || _ui.Device.Connected != ui.Device.Connected;
            _ui = ui;
            var (name, connected) = (ui.Device.Name, ui.Device.Connected);
            var working = ui.Activity is DeviceActivity.Connecting or DeviceActivity.Disconnecting;
            var battery = working ? null : ui.Device.Battery;

            _busy.IsActive = working;
            _track.Visibility = ShowIf(!working);
            _charge.Visibility = ShowIf(battery > 0);
            if (battery is > 0 and var percent)
            {
                _charge.Style = _style("Battery" + ui.BatteryLevel);
                _charge.Data = Arc(percent / 100.0);
            }
            _icon.Opacity = connected || working ? 1 : 0.5;

            // An action looks like one; a state doesn't.
            var click = !ui.Device.CanConnect ? Strings.DeviceSettings : connected ? Strings.DeviceDisconnect : Strings.DeviceConnect;
            var action = ui.Progress.Length == 0 && (_hot || !connected);
            _state.Style = _style(action ? "AccentCaption" : "RowDescription");
            _state.TextWrapping = TextWrapping.NoWrap; // pointing at it mustn't change its height
            _state.TextTrimming = TextTrimming.CharacterEllipsis;
            _state.Text = action ? click : ui.State;
            _playing.Visibility = ShowIf(ui.IsOutput && !action && !working);

            _useForSound.IsChecked = ui.IsOutput;
            _useForSound.IsEnabled = connected && !working && !ui.IsOutput; // it's turned off by choosing another
            _keepAwake.IsChecked = ui.KeepAwake;
            _blockMicrophone.Item.Visibility = ShowIf(ui.MicrophoneBlocked is not null);
            _blockMicrophone.IsChecked = ui.MicrophoneBlocked is true;
            _disconnectOnLock.IsChecked = ui.DisconnectOnLock;
            _reconnectOnUnlock.IsChecked = ui.ReconnectOnUnlock;

            // The name is in the tip as well, as a long one is cut short.
            var tip = ui.Activity == DeviceActivity.Failed ? Strings.DeviceConnectFailedBody(name)
                : !ui.Device.CanConnect ? Strings.StatusLine(name, click)
                : connected ? Strings.DeviceDisconnectTip(name) : Strings.DeviceConnectTip(name);
            ToolTipService.SetToolTip(_button, tip);
            // Narrator says the device and how it is, then what a click does; and how a click went, when it's done.
            var state = Strings.StatusLine(name, ui.State);
            AutomationProperties.SetName(_button, state);
            AutomationProperties.SetHelpText(_button, tip);
            if (changed)
                FrameworkElementAutomationPeer.FromElement(_button)?.RaiseNotificationEvent(
                    AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, state, "device");
        }

        // Clockwise from the top. A full circle would start where it ends and draw nothing, so it stops just short.
        private static PathGeometry Arc(double share)
        {
            var (centre, radius, angle) = (RingSize / 2, (RingSize - RingStroke) / 2, Math.Min(share, 0.9999) * 2 * Math.PI);
            return new PathGeometry
            {
                Figures =
                {
                    new PathFigure
                    {
                        StartPoint = new Point(centre, centre - radius),
                        Segments =
                        {
                            new ArcSegment
                            {
                                Point = new Point(centre + radius * Math.Sin(angle), centre - radius * Math.Cos(angle)),
                                Size = new Size(radius, radius),
                                IsLargeArc = share > 0.5,
                                SweepDirection = SweepDirection.Clockwise,
                            },
                        },
                    },
                },
            };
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
                ProtectionStatus.Disabled => (Strings.SettingsDisabledDescription, "Alert"),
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
