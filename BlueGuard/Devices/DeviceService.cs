// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using BlueGuard.Core.Devices;
using Microsoft.UI.Dispatching;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Media.Devices;
using Classic = Windows.Devices.Bluetooth.BluetoothDevice;
using LowEnergy = Windows.Devices.Bluetooth.BluetoothLEDevice;

namespace BlueGuard.Devices;

internal enum DeviceActivity { None, Connecting, Disconnecting, Failed }

// The Bluetooth devices worth showing, kept current, and connecting or disconnecting their audio.
// Everything here runs on the UI thread; the watchers' events are brought over to it.
internal sealed class DeviceService
{
    private const string ConnectedProperty = "System.Devices.Aep.IsConnected";
    private const string AepContainerProperty = "System.Devices.Aep.ContainerId";
    private const string CategoryProperty = "System.Devices.Aep.Category";
    private const string ContainerProperty = "System.Devices.ContainerId";
    // ponytail: undocumented, but what Windows' own Bluetooth page reads. If it goes, no level is shown.
    private const string BatteryProperty = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";

    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan BatteryDelay = TimeSpan.FromSeconds(5); // it's reported a little after connecting
    private static readonly TimeSpan BatteryInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _refresh, _lateRefresh, _poll;
    private readonly Dictionary<string, (DeviceInformation Info, bool LowEnergy)> _links = [];
    private readonly Dictionary<string, DeviceActivity> _activity = [];
    private readonly List<DeviceWatcher> _watchers = []; // referenced, or they'd be collected and stop
    private IReadOnlyList<Radio> _radios = [];
    private ILookup<string, string> _audio = Array.Empty<string>().ToLookup(x => x);
    private Dictionary<string, string> _outputs = [];
    private ILookup<string, Microphone> _microphones = Array.Empty<Microphone>().ToLookup(m => m.Device);
    private bool _refreshing;

    public DeviceService(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        _refresh = Timer(Settle);
        _lateRefresh = Timer(BatteryDelay);

        DispatcherQueueTimer Timer(TimeSpan interval)
        {
            var timer = dispatcher.CreateTimer();
            timer.Interval = interval;
            timer.IsRepeating = false;
            timer.Tick += (_, _) => RefreshAsync();
            return timer;
        }

        _poll = dispatcher.CreateTimer();
        _poll.Interval = BatteryInterval;
        _poll.Tick += (_, _) => RefreshAsync();
        MediaDevice.DefaultAudioRenderDeviceChanged += (_, _) => dispatcher.TryEnqueue(() => _refresh.Start());
    }

    // Empty while Bluetooth is off.
    public IReadOnlyList<BluetoothDevice> Devices { get; private set; } = [];

    public DeviceActivity ActivityOf(string id) => _activity.GetValueOrDefault(id);

    // The device's sound output, while it's connected.
    public string? OutputOf(string id) => _outputs.GetValueOrDefault(id);

    // Whether apps are kept from using the device's microphone; null if it has none.
    public bool? MicrophoneBlocked(string id) => _microphones[id].Any() ? _microphones[id].All(m => m.Blocked) : null;

    public void BlockMicrophone(string id, bool block)
    {
        foreach (var microphone in _microphones[id]) Microphones.Block(microphone.Id, block);
        _microphones = Microphones.Find().ToLookup(m => m.Device);
        RefreshAsync(); // one already under way may have read them before
    }

    // Battery levels change without any event, so they're read again and again while they're on show.
    public bool OnShow
    {
        set
        {
            if (value) _poll.Start();
            else _poll.Stop();
        }
    }

    public event EventHandler? Changed;
    public event EventHandler<string>? ConnectFailed; // with the device's name

    public void Start()
    {
        Watch(Classic.GetDeviceSelectorFromPairingState(true), lowEnergy: false);
        Watch(LowEnergy.GetDeviceSelectorFromPairingState(true), lowEnergy: true);
    }

    // For when the list is about to be looked at.
    public void Refresh()
    {
        foreach (var id in _activity.Where(a => a.Value == DeviceActivity.Failed).Select(a => a.Key).ToList())
            _activity.Remove(id);
        RefreshAsync();
    }

    // Connects the device's audio, or disconnects it if it's connected.
    public void Toggle(string id) => _ = SetConnectedAsync(id, Devices.FirstOrDefault(d => d.Id == id) is { Connected: false });

    // Returns whether it's now as asked. Quiet keeps a failed connection to itself.
    public async Task<bool> SetConnectedAsync(string id, bool connect, bool quiet = false)
    {
        if (Devices.FirstOrDefault(d => d.Id == id) is not { CanConnect: true } device
            || ActivityOf(id) is DeviceActivity.Connecting or DeviceActivity.Disconnecting) return false;
        // Asked of the watchers, which know before the list does.
        bool Done() => Build([]).Any(d => d.Id == id && d.Connected) == connect;
        if (Done()) return true;

        _activity[id] = connect ? DeviceActivity.Connecting : DeviceActivity.Disconnecting;
        Changed?.Invoke(this, EventArgs.Empty);

        var filters = _audio[id].ToList();
        await Task.Run(() => filters.ForEach(f => BluetoothAudio.Request(f, connect)));

        // Windows answers at once and connects in its own time.
        for (var waited = TimeSpan.Zero; waited < ConnectTimeout && !Done(); waited += Settle)
            await Task.Delay(Settle);

        var done = Done();
        if (done || !connect || quiet) _activity.Remove(id);
        else
        {
            _activity[id] = DeviceActivity.Failed;
            ConnectFailed?.Invoke(this, device.Name);
        }
        RefreshAsync();
        return done;
    }

    private void Watch(string selector, bool lowEnergy)
    {
        var watcher = DeviceInformation.CreateWatcher(selector,
            [ConnectedProperty, AepContainerProperty, CategoryProperty], DeviceInformationKind.AssociationEndpoint);
        watcher.Added += (_, info) => OnUi(() => _links[info.Id] = (info, lowEnergy));
        watcher.Removed += (_, update) => OnUi(() => _links.Remove(update.Id));
        watcher.Updated += (_, update) => OnUi(() =>
        {
            if (!_links.TryGetValue(update.Id, out var link)) return;
            link.Info.Update(update);
            if (update.Properties.ContainsKey(ConnectedProperty)) _lateRefresh.Start();
        });
        watcher.Start();
        _watchers.Add(watcher);

        // Changes come in bursts, so they're gathered up for a moment.
        void OnUi(Action change) => _dispatcher.TryEnqueue(() =>
        {
            change();
            _refresh.Start();
        });
    }

    private async void RefreshAsync()
    {
        if (_refreshing)
        {
            _refresh.Start();
            return;
        }
        _refreshing = true;
        try
        {
            var batteries = FindAsync("System.Devices.DeviceInstanceId:~<\"BTH\"", DeviceInformationKind.Device, BatteryProperty);
            var audio = FindAsync(BluetoothAudio.Selector, DeviceInformationKind.DeviceInterface);
            var outputs = AudioOutputs.FindAsync();
            var microphones = Task.Run(Microphones.Find);
            // Read afresh each time: a Radio from before sleep or a driver reset goes stale.
            var radios = (await Radio.GetRadiosAsync()).Where(r => r.Kind == RadioKind.Bluetooth).ToList();
            foreach (var radio in _radios) radio.StateChanged -= OnRadioChanged;
            foreach (var radio in radios) radio.StateChanged += OnRadioChanged;
            _radios = radios;

            _audio = (await audio).Where(f => f.IsEnabled).ToLookup(f => Id(f, ContainerProperty), f => f.Id);
            _outputs = await outputs;
            _microphones = (await microphones).ToLookup(m => m.Device);
            var levels = (await batteries)
                .Where(d => d.Properties[BatteryProperty] is byte)
                .Select(d => new DeviceBattery(Id(d, ContainerProperty), d.Id.StartsWith("BTHLE", StringComparison.OrdinalIgnoreCase), (byte)d.Properties[BatteryProperty]))
                .ToList();
            Devices = radios.Any(r => r.State == RadioState.On) ? Build(levels) : [];
        }
        catch (Exception)
        {
            // An adapter that's coming or going can fail any of these; its next change refreshes again.
        }
        finally { _refreshing = false; }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private List<BluetoothDevice> Build(List<DeviceBattery> batteries) => DeviceList.Build(
        _links.Values.Select(l => new DeviceLink(Id(l.Info, AepContainerProperty), l.Info.Name, l.LowEnergy,
            Value(l.Info, ConnectedProperty) is true, Value(l.Info, CategoryProperty) as string[] ?? [])),
        batteries, _audio.Select(a => a.Key).ToHashSet());

    private void OnRadioChanged(Radio sender, object args) => _dispatcher.TryEnqueue(() => _refresh.Start());

    private static Task<DeviceInformationCollection> FindAsync(string selector, DeviceInformationKind kind, params string[] properties) =>
        DeviceInformation.FindAllAsync(selector, [ContainerProperty, .. properties], kind).AsTask();

    // Windows gives all parts of one physical device the same container.
    private static string Id(DeviceInformation info, string property) => Value(info, property)?.ToString() ?? info.Id;

    private static object? Value(DeviceInformation info, string property) => info.Properties.GetValueOrDefault(property);
}
