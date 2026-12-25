// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

#if DEBUG
using System.Globalization;
using BlueGuard.Core.Devices;
using BlueGuard.Core.Protection;
using BlueGuard.Devices;
using BlueGuard.Resources;
using BlueGuard.Tray;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace BlueGuard.Views;

// Store screenshots. `BlueGuard.exe --store-capture <language> <folder>` renders the window and tray menu
// with sample states into the folder and exits: no tray icon, no protection, no settings touched.
// Run by build/Capture-StoreScreens.ps1; not in Release builds.
internal static class StoreCapture
{
    private static readonly string[] Args = Environment.GetCommandLineArgs();

    public static bool Requested => Args.Length == 4 && Args[1] == "--store-capture";

    public static async void Run()
    {
        var (language, path) = (Args[2], Args[3]);
        try
        {
            SetLanguage(language);
            await CaptureAsync(await global::Windows.Storage.StorageFolder.GetFolderFromPathAsync(path));
        }
        catch (Exception e)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(path, "error.txt"), e.ToString());
        }
        SetLanguage(""); // the override is saved with the app's data and would outlive this run
        Application.Current.Exit();
    }

    private static void SetLanguage(string language)
    {
        global::Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = language;
        if (language.Length == 0) return;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(language);
    }

    private static async Task CaptureAsync(global::Windows.Storage.StorageFolder folder)
    {
        var window = new SettingsWindow();
        window.PrepareCapture();
        window.Activate();
        await Task.Delay(1500);

        var wifi = new RadioUi(RadioType.WiFi, true, ProtectionStatus.Active, null);
        static ShortcutUi Keys(Shortcut shortcut, bool on) =>
            new(on, GlobalHotkey.Describe(GlobalHotkey.DefaultModifiers, GlobalHotkey.DefaultKey(shortcut)), true);
        UiState Sample(RadioUi bluetooth) => new(true, bluetooth, wifi,
            RespectAirplaneMode: true, NotifyOnRestore: true, Startup: true, ReopenAfterToggle: true,
            ProtectionShortcut: Keys(Shortcut.Protection, true), HeadphonesShortcut: Keys(Shortcut.Headphones, true), PauseOnEnergySaver: false,
            Devices:
            [
                new(new("1", "Studio Headphones", DeviceKind.Headphones, true, 80, true), DeviceActivity.None),
                new(new("2", "Kitchen Speaker", DeviceKind.Speaker, false, null, true), DeviceActivity.None),
                new(new("3", "Travel Mouse", DeviceKind.Mouse, true, 45, false), DeviceActivity.None),
                new(new("4", "Compact Keyboard", DeviceKind.Keyboard, true, 100, false), DeviceActivity.None),
            ]);

        var active = Sample(new RadioUi(RadioType.Bluetooth, true, ProtectionStatus.Active, null));
        var paused = Sample(new RadioUi(RadioType.Bluetooth, true, ProtectionStatus.Paused, DateTimeOffset.Now.Date.AddHours(15)));
        await window.CaptureAsync(folder, "active-dark", active, ElementTheme.Dark);
        await window.CaptureAsync(folder, "paused-light", paused, ElementTheme.Light);

        // The tray menu, and its Pause submenu to go beside it.
        using var tray = new TrayService();
        tray.Update(active);
        var pause = tray.Menu.Items.OfType<MenuFlyoutSubItem>().First();
        await window.CaptureMenuAsync(folder, "tray-dark", tray.Menu.Items, ElementTheme.Dark, highlight: pause);
        await window.CaptureMenuAsync(folder, "tray-pause-dark", pause.Items, ElementTheme.Dark);
    }
}

public sealed partial class SettingsWindow
{
    // A right-to-left element renders outside its bitmap, so what's rendered stays left-to-right and
    // its children carry the direction instead.
    internal void PrepareCapture()
    {
        RootGrid.FlowDirection = FlowDirection.LeftToRight;
        foreach (var child in RootGrid.Children.OfType<FrameworkElement>()) child.FlowDirection = Strings.FlowDirection;
    }

    // Renders the window's real XAML at 3x, so captures stay sharp on any display.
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

    // Renders the tray's own menu items in a real MenuFlyoutPresenter (an open menu is a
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
}
#endif
