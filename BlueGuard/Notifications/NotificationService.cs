// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Security;
using BlueGuard.Resources;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace BlueGuard.Notifications;

internal sealed class NotificationService
{
    // Toast arguments, handed back through the Activated callback.
    public const string OpenArgument = "open";
    public const string PauseArgument = "pause";
    public const string TurnOffArgument = "turnoff";

    private readonly ToastNotifier _notifier = ToastNotificationManager.CreateToastNotifier();

    // onActivated runs on a background thread with the clicked button's argument (or OpenArgument).
    // A notification replaces the last one with its tag, so a connection that keeps dropping doesn't pile them up.
    public void Show(string tag, string body, Action<string> onActivated, params (string Label, string Argument)[] actions)
    {
        var notification = Create(body, actions);
        notification.Tag = tag;
        notification.Activated += (_, args) =>
        {
            if (args is ToastActivatedEventArgs { Arguments: var argument })
                onActivated(argument);
        };
        _notifier.Show(notification);
    }

    // A passing note, such as feedback for the shortcut: each replaces the last, and none stays in
    // Notification Center.
    public void ShowBrief(string body)
    {
        var notification = Create(body, []);
        notification.Tag = "brief";
        notification.ExpirationTime = DateTimeOffset.Now.AddSeconds(10);
        _notifier.Show(notification);
    }

    private static ToastNotification Create(string body, (string Label, string Argument)[] actions)
    {
        var buttons = string.Concat(actions.Select(a =>
            $"""<action content="{SecurityElement.Escape(a.Label)}" arguments="{a.Argument}" activationType="foreground"/>"""));

        var doc = new XmlDocument();
        doc.LoadXml($"""
            <toast launch="{OpenArgument}" activationType="foreground">
              <visual>
                <binding template="ToastGeneric">
                  <text>{SecurityElement.Escape(Strings.AppName)}</text>
                  <text>{SecurityElement.Escape(body)}</text>
                  <image placement="appLogoOverride" src="ms-appx:///Assets/Logo/Square44x44Logo.png"/>
                </binding>
              </visual>
              {(buttons.Length > 0 ? $"<actions>{buttons}</actions>" : "")}
            </toast>
            """);

        return new ToastNotification(doc);
    }
}
