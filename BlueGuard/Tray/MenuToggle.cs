// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Resources;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace BlueGuard.Tray;

// A menu item that reads as a switch: its own icon, a title with an optional status line under it, and a
// small switch on the right. A checkmark or a tinted icon is easy to misread as on, off or disabled.
internal sealed class MenuToggle
{
    private const string Xmlns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

    // The default MenuFlyoutItem template (WinUI 2.1 generic.xaml) with the text swapped for a presenter
    // of Tag. It keeps the name "TextBlock", so the visual states still colour it.
    private const string Template = $$"""
        <ControlTemplate {{Xmlns}} TargetType="MenuFlyoutItem">
          <Grid x:Name="LayoutRoot" Padding="{TemplateBinding Padding}" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                BorderThickness="{TemplateBinding BorderThickness}" Margin="{ThemeResource MenuFlyoutItemMargin}" CornerRadius="{TemplateBinding CornerRadius}">
            <VisualStateManager.VisualStateGroups>
              <VisualStateGroup x:Name="CommonStates">
                <VisualState x:Name="Normal" />
                <VisualState x:Name="PointerOver">
                  <VisualState.Setters>
                    <Setter Target="LayoutRoot.Background" Value="{ThemeResource MenuFlyoutItemBackgroundPointerOver}" />
                    <Setter Target="TextBlock.Foreground" Value="{ThemeResource MenuFlyoutItemForegroundPointerOver}" />
                    <Setter Target="IconContent.Foreground" Value="{ThemeResource MenuFlyoutItemForegroundPointerOver}" />
                  </VisualState.Setters>
                </VisualState>
                <VisualState x:Name="Pressed">
                  <VisualState.Setters>
                    <Setter Target="LayoutRoot.Background" Value="{ThemeResource MenuFlyoutItemBackgroundPressed}" />
                    <Setter Target="TextBlock.Foreground" Value="{ThemeResource MenuFlyoutItemForegroundPressed}" />
                    <Setter Target="IconContent.Foreground" Value="{ThemeResource MenuFlyoutItemForegroundPressed}" />
                  </VisualState.Setters>
                </VisualState>
                <VisualState x:Name="Disabled">
                  <VisualState.Setters>
                    <Setter Target="LayoutRoot.Background" Value="{ThemeResource MenuFlyoutItemBackgroundDisabled}" />
                    <Setter Target="TextBlock.Foreground" Value="{ThemeResource MenuFlyoutItemForegroundDisabled}" />
                    <Setter Target="IconContent.Foreground" Value="{ThemeResource MenuFlyoutItemForegroundDisabled}" />
                  </VisualState.Setters>
                </VisualState>
              </VisualStateGroup>
              <VisualStateGroup x:Name="CheckPlaceholderStates">
                <VisualState x:Name="NoPlaceholder" />
                <VisualState x:Name="CheckPlaceholder">
                  <VisualState.Setters>
                    <Setter Target="TextBlock.Margin" Value="{ThemeResource MenuFlyoutItemPlaceholderThemeThickness}" />
                  </VisualState.Setters>
                </VisualState>
                <VisualState x:Name="IconPlaceholder">
                  <VisualState.Setters>
                    <Setter Target="TextBlock.Margin" Value="{ThemeResource MenuFlyoutItemPlaceholderThemeThickness}" />
                    <Setter Target="IconRoot.Visibility" Value="Visible" />
                  </VisualState.Setters>
                </VisualState>
                <VisualState x:Name="CheckAndIconPlaceholder">
                  <VisualState.Setters>
                    <Setter Target="TextBlock.Margin" Value="{ThemeResource MenuFlyoutItemDoublePlaceholderThemeThickness}" />
                    <Setter Target="IconRoot.Margin" Value="{ThemeResource MenuFlyoutItemPlaceholderThemeThickness}" />
                    <Setter Target="IconRoot.Visibility" Value="Visible" />
                  </VisualState.Setters>
                </VisualState>
              </VisualStateGroup>
              <VisualStateGroup x:Name="PaddingSizeStates">
                <VisualState x:Name="DefaultPadding" />
                <VisualState x:Name="NarrowPadding">
                  <Storyboard>
                    <ObjectAnimationUsingKeyFrames Storyboard.TargetName="LayoutRoot" Storyboard.TargetProperty="Padding">
                      <DiscreteObjectKeyFrame KeyTime="0" Value="{ThemeResource MenuFlyoutItemThemePaddingNarrow}" />
                    </ObjectAnimationUsingKeyFrames>
                  </Storyboard>
                </VisualState>
              </VisualStateGroup>
            </VisualStateManager.VisualStateGroups>
            <Viewbox x:Name="IconRoot" HorizontalAlignment="Left" VerticalAlignment="Center" Width="16" Height="16" Visibility="Collapsed">
              <ContentPresenter x:Name="IconContent" Content="{TemplateBinding Icon}" Foreground="{TemplateBinding Foreground}" />
            </Viewbox>
            <ContentPresenter x:Name="TextBlock" Content="{TemplateBinding Tag}" Foreground="{TemplateBinding Foreground}"
                              HorizontalContentAlignment="Stretch" VerticalAlignment="Center" />
          </Grid>
        </ControlTemplate>
        """;

    // A switch drawn with ToggleSwitch's own brushes, so it follows the theme and the app's accent.
    private const string Switch = $$"""
        <Grid {{Xmlns}} Width="40" Height="20" VerticalAlignment="Center">
          <Border x:Name="Off" CornerRadius="10" BorderThickness="1" Background="{ThemeResource ToggleSwitchFillOff}" BorderBrush="{ThemeResource ToggleSwitchStrokeOff}">
            <Ellipse Width="12" Height="12" Margin="3,0" HorizontalAlignment="Left" Fill="{ThemeResource ToggleSwitchKnobFillOff}" />
          </Border>
          <Border x:Name="On" CornerRadius="10" Background="{ThemeResource ToggleSwitchFillOn}">
            <Ellipse Width="12" Height="12" Margin="4,0" HorizontalAlignment="Right" Fill="{ThemeResource ToggleSwitchKnobFillOn}" />
          </Border>
        </Grid>
        """;

    private static readonly Thickness ItemPadding = new(11, 5, 11, 5);

    private static ControlTemplate? _template;

    private readonly IconElement _onIcon, _offIcon;
    private readonly TextBlock _status, _hint;
    private readonly FrameworkElement _switch, _on, _off;
    private readonly bool _readOnly;
    private bool _isChecked;
    private UIElement? _root;

    // Read-only shows no switch and can't be clicked, but isn't dimmed as a disabled item would be.
    public MenuToggle(string text, double minWidth, IconElement onIcon, IconElement? offIcon = null, bool readOnly = false)
    {
        _readOnly = readOnly;
        _onIcon = onIcon;
        _offIcon = offIcon ?? onIcon;

        _status = Caption();
        _hint = Caption();
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _switch = (FrameworkElement)XamlReader.Load(Switch);
        _on = (FrameworkElement)_switch.FindName("On");
        _off = (FrameworkElement)_switch.FindName("Off");

        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = text }, _status } };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(24, 0, 0, 0), Children = { _hint, _switch } };
        Grid.SetColumn(right, 1);

        Item = new MenuFlyoutItem
        {
            Text = text, // not drawn by the template, but still what Narrator reads
            MinWidth = minWidth,
            Template = _template ??= (ControlTemplate)XamlReader.Load(Template),
            Tag = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } },
                Children = { label, right },
            },
        };
        // A MenuFlyoutItem that's invoked closes its menu, and in a submenu nothing can cancel that, so
        // clicks and Enter/Space are taken before the item sees them. The tray closes the menu itself
        // when it should. Click is left for Narrator's Invoke.
        Item.Click += (_, _) => Flip();
        Item.Loaded += (_, _) => HookTemplateRoot();
        Item.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (VirtualKey.Enter or VirtualKey.Space)) return;
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown) Flip();
        };
        Item.PreviewKeyUp += (_, e) => e.Handled |= e.Key is VirtualKey.Enter or VirtualKey.Space;
        // H.NotifyIcon's tray window pins top-level items to 32px with no vertical padding
        // (microsoft-ui-xaml#7374), which clips a status line; this item sizes itself instead.
        Item.RegisterPropertyChangedCallback(FrameworkElement.HeightProperty, (_, _) =>
        {
            if (!double.IsNaN(Item.Height)) Item.Height = double.NaN;
        });
        Item.RegisterPropertyChangedCallback(Control.PaddingProperty, (_, _) =>
        {
            if (Item.Padding != ItemPadding) Item.Padding = ItemPadding;
        });
        Item.MinHeight = 32;
        Item.Padding = ItemPadding;

        Item.IsHitTestVisible = !readOnly;
        _switch.Opacity = readOnly ? 0 : 1; // its space stays, so hints line up with the other items'
        IsChecked = false;
    }

    public MenuFlyoutItem Item { get; }

    private void Flip()
    {
        if (_readOnly) return;
        IsChecked = !IsChecked;
        Toggled?.Invoke(this, IsChecked);
    }

    // The template's root sees pointer events before the item does; handled there, they never invoke it.
    private void HookTemplateRoot()
    {
        if (VisualTreeHelper.GetChildrenCount(Item) == 0 || VisualTreeHelper.GetChild(Item, 0) is not UIElement root || root == _root)
            return;
        _root = root;
        var pressed = false;
        root.PointerPressed += (_, e) => { pressed = true; e.Handled = true; };
        root.PointerReleased += (_, e) =>
        {
            e.Handled = true;
            if (!pressed) return;
            pressed = false;
            Flip();
        };
        root.PointerExited += (_, _) => pressed = false;
        root.PointerCaptureLost += (_, _) => pressed = false;
    }

    public event EventHandler<bool>? Toggled;

    // The template only dims the text. Set here because IsEnabledChanged isn't raised while the menu is closed.
    public bool IsEnabled
    {
        set
        {
            Item.IsEnabled = value;
            _switch.Opacity = _onIcon.Opacity = _offIcon.Opacity = value ? 1 : 0.4;
        }
    }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            _isChecked = value;
            Item.Icon = value ? _onIcon : _offIcon;
            _on.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            _off.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            if (!_readOnly) AutomationProperties.SetItemStatus(Item, value ? Strings.StateOn : Strings.StateOff);
        }
    }

    // A second line under the title, such as "Paused until 2:15 PM". Empty hides it.
    public string Status
    {
        set
        {
            Show(_status, value);
            AutomationProperties.SetHelpText(Item, value);
        }
    }

    // Small text beside the switch, such as a keyboard shortcut. Empty hides it.
    public string Hint
    {
        set => Show(_hint, value);
    }

    private static void Show(TextBlock block, string text)
    {
        block.Text = text;
        block.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // Inherits the item's foreground, so it dims with it; the opacity makes it secondary.
    private static TextBlock Caption() => new()
    {
        Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
        Opacity = 0.7,
        Visibility = Visibility.Collapsed,
    };
}
