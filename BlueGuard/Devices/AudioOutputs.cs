// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using System.Runtime.InteropServices;
using Windows.Devices.Enumeration;
using Windows.Media.Audio;
using Windows.Media.Devices;
using Windows.Media.Render;
using Microsoft.UI.Dispatching;

namespace BlueGuard.Devices;

// Windows' sound outputs by the device they belong to, and choosing the one apps play through.
internal static partial class AudioOutputs
{
    private const string ContainerProperty = "System.Devices.ContainerId";
    private const string FormFactorProperty = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e} 0"; // PKEY_AudioEndpoint_FormFactor

    // Only outputs that are there now. Older Windows gives headphones a second one for calls, whose form
    // factor (headset, 5) is above the music one's (headphones, 3).
    public static async Task<Dictionary<string, string>> FindAsync() =>
        (await DeviceInformation.FindAllAsync(MediaDevice.GetAudioRenderSelector(), [ContainerProperty, FormFactorProperty]))
            .Where(o => o.IsEnabled && o.Properties[ContainerProperty] is not null)
            .OrderBy(o => o.Properties[FormFactorProperty] as uint? ?? uint.MaxValue)
            .GroupBy(o => o.Properties[ContainerProperty].ToString()!)
            .ToDictionary(g => g.Key, g => g.First().Id);

    public static string Current => MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);

    public static void Use(string output)
    {
        // \\?\SWD#MMDEVAPI#{0.0.0.00000000}.{…}#{…}: the middle is the id Core Audio knows it by.
        if (output.Split('#') is not [_, _, var id, ..]) return;
        for (var role = 0; role < 3; role++) SetPolicy(SetDefaultEndpoint, id, role); // general sound, media, calls
    }

    // Two methods of IPolicyConfig, by their place in the interface. Both take an endpoint's id and a number.
    public const int SetDefaultEndpoint = 13, SetEndpointVisibility = 14;

    // ponytail: undocumented, but the same calls Windows' own sound settings make, and there are no public ones.
    // If they go, choosing an output does nothing.
    public static unsafe void SetPolicy(int method, string id, int value)
    {
        var policyConfigClient = new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
        var policyConfig = new Guid("F8679F50-850A-41CF-9C72-430F290290C8");
        if (CoCreateInstance(in policyConfigClient, 0, 1, in policyConfig, out var config) != 0) return;
        fixed (char* name = id)
            ((delegate* unmanaged[Stdcall]<nint, char*, int, int>)(*(nint**)config)[method])(config, name, value);
        Marshal.Release(config);
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);
}

// Headphones switch off, or miss the start of a sound, when nothing has played for a while. A stream of
// silence keeps them awake. An open stream also keeps the PC from sleeping, so it stops while the PC sits unused.
internal sealed partial class KeepAwake
{
    private static readonly TimeSpan UnusedAfter = TimeSpan.FromMinutes(5), CheckEvery = TimeSpan.FromSeconds(15);

    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _check;
    private readonly Dictionary<string, AudioGraph?> _streams = []; // null while it's being opened
    private HashSet<string> _outputs = [];

    public KeepAwake(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        _check = dispatcher.CreateTimer();
        _check.Interval = CheckEvery;
        _check.Tick += (_, _) => Apply();
    }

    public void Set(IEnumerable<string> outputs)
    {
        _outputs = [.. outputs];
        if (_outputs.Count == 0) _check.Stop();
        else if (!_check.IsRunning) _check.Start();
        Apply();
    }

    private void Apply()
    {
        HashSet<string> wanted = SinceLastInput() < UnusedAfter ? _outputs : [];
        foreach (var output in _streams.Keys.Except(wanted).ToList()) Close(output);
        foreach (var output in wanted.Except(_streams.Keys).ToList()) Open(output);
    }

    private void Close(string output)
    {
        if (_streams.Remove(output, out var stream)) stream?.Dispose();
    }

    private async void Open(string output)
    {
        _streams[output] = null;
        AudioGraph? stream = null;
        try
        {
            var settings = new AudioGraphSettings(AudioRenderCategory.Other) { PrimaryRenderDevice = await DeviceInformation.CreateFromIdAsync(output) };
            stream = (await AudioGraph.CreateAsync(settings)).Graph;
            // ponytail: plain silence; a few headphones only stay on for a signal, which would take inaudible noise.
            if (stream is not null && (await stream.CreateDeviceOutputNodeAsync()).Status == AudioDeviceNodeCreationStatus.Success
                && _streams.TryGetValue(output, out var other) && other is null)
            {
                stream.UnrecoverableErrorOccurred += (_, _) => _dispatcher.TryEnqueue(() => Close(output)); // the next check opens it again
                stream.Start();
                _streams[output] = stream;
                return;
            }
        }
        catch (Exception)
        {
            // The device went while it was being opened.
        }
        stream?.Dispose();
        if (_streams.TryGetValue(output, out var current) && current is null) _streams.Remove(output);
    }

    private static TimeSpan SinceLastInput()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size, Time;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLastInputInfo(ref LastInputInfo info);
}
