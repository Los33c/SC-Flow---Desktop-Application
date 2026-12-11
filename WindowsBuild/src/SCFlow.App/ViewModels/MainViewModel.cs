using System.IO;
using System.Collections.ObjectModel;

using System.Windows;
using System.Windows.Threading;
using SCFlow.App.Bluetooth;
using SCFlow.Protocol.Device;
using SCFlow.Protocol.Transport;

namespace SCFlow.App.ViewModels;

public sealed partial class MainViewModel : Observable
{
    private readonly Dispatcher _ui = Application.Current.Dispatcher;
    private Headset? _headset;
    private IHeadsetLink? _connection;
    private PairedDevice? _selectedDevice;
    private string _status = "Pick your headphones and press Connect.";
    private bool _isConnected, _isBusy;
    private CancellationTokenSource? _pollCts;

    public MainViewModel()
    {
        RefreshDevicesCommand = new RelayCommand(RefreshDevicesAsync, () => !IsBusy);
        ConnectCommand = new RelayCommand(ConnectAsync, () => !IsBusy && !IsConnected && SelectedDevice != null);
        DisconnectCommand = new RelayCommand(DisconnectAsync, () => IsConnected);
        RefreshStateCommand = new RelayCommand(() => _headset?.RefreshAsync() ?? Task.CompletedTask, () => IsConnected);
        PlaybackCommand = new RelayCommand(p => _headset!.SendPlaybackAsync(Enum.Parse<PlaybackCommand>((string)p!)), _ => IsConnected && HasPlayback);
        PowerOffCommand = new RelayCommand(PowerOffAsync, () => IsConnected && CanPowerOff);
        PairingModeCommand = new RelayCommand(PairingModeAsync, () => IsConnected && CanEnterPairingMode);
        SendRawCommand = new RelayCommand(SendRawAsync, () => IsConnected);
        RefreshPeersCommand = new RelayCommand(() => _headset!.RefreshPairedDevicesAsync(), () => IsConnected && CanManageDevices);
        ClearLogCommand = new RelayCommand(() => { Log.Clear(); return Task.CompletedTask; });
        CopyLogCommand = new RelayCommand(() =>
        {
            Clipboard.SetText(string.Join(Environment.NewLine, Log.Select(l => $"{l.TimeText} {l.Direction} {l.Text}")));
            return Task.CompletedTask;
        });
        _ambientDebounce = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Normal, (_, _) => FlushAmbient(), _ui) { IsEnabled = false };
        _eqDebounce = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Normal, (_, _) => FlushEq(), _ui) { IsEnabled = false };
        _volumeDebounce = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Normal, (_, _) => FlushVolume(), _ui) { IsEnabled = false };
        InitExtras();
    }

    public ObservableCollection<PairedDevice> Devices { get; } = new();
    public PairedDevice? SelectedDevice
    {
        get => _selectedDevice;
        set { if (Set(ref _selectedDevice, value)) { RaiseHeader(); if (!IsConnected) _ = FetchSonyAssetsAsync(); } }
    }
    public string Status { get => _status; set => Set(ref _status, value); }
    public bool IsConnected { get => _isConnected; private set { if (Set(ref _isConnected, value)) OnPropertyChanged(nameof(IsDisconnected)); } }
    public bool IsDisconnected => !IsConnected;
    public bool IsBusy
    {
        get => _isBusy;
        private set { if (Set(ref _isBusy, value)) System.Windows.Input.CommandManager.InvalidateRequerySuggested(); }
    }

    public bool NoNcAsm => IsConnected && !HasNcAsm;
    public bool NoEq => IsConnected && !HasEq && !HasClearBass;
    public bool NoSettings => IsConnected && !HasSettings;
    public bool NoPlayback => IsConnected && !HasPlayback;
    public bool NoVolume => IsConnected && !HasVolume;

    public RelayCommand RefreshDevicesCommand { get; }
    public RelayCommand ConnectCommand { get; }
    public RelayCommand DisconnectCommand { get; }
    public RelayCommand RefreshStateCommand { get; }
    public RelayCommand PlaybackCommand { get; }
    public RelayCommand PowerOffCommand { get; }
    public RelayCommand PairingModeCommand { get; }
    public RelayCommand SendRawCommand { get; }
    public RelayCommand ClearLogCommand { get; }
    public RelayCommand CopyLogCommand { get; }

    public async Task RefreshDevicesAsync()
    {
        IsBusy = true;
        try
        {
            Status = "Looking for paired Bluetooth devices…";
            var list = await RfcommConnector.GetPairedDevicesAsync();
            var previous = SelectedDevice?.Id;
            Devices.Clear();
            foreach (var d in list) Devices.Add(d);
            SelectedDevice = Devices.FirstOrDefault(d => d.Id == previous)
                ?? Devices.FirstOrDefault(d => d.IsConnected && RfcommConnector.LooksLikeSony(d.Name))
                ?? Devices.FirstOrDefault(d => RfcommConnector.LooksLikeSony(d.Name))
                ?? Devices.FirstOrDefault();
            Status = Devices.Count == 0
                ? "No paired headphones found. Pair them in Windows Bluetooth settings first."
                : "Pick your headphones and press Connect.";
        }
        finally { IsBusy = false; }
    }

    private async Task ConnectAsync()
    {
        var device = SelectedDevice!;
        IsBusy = true;
        try
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    await ConnectOnceAsync(device);
                    break;
                }
                catch (Exception ex) when (attempt < 4 && IsDroppedLink(ex))
                {
                    AddLog("ℹ", $"Headset dropped the link during setup ({ex.Message.Trim()}); retrying ({attempt}/3)…");
                    await TearDownAsync();
                    Status = $"Headset dropped the connection, retrying ({attempt}/3)…";
                    await Task.Delay(1500 * attempt);
                }
            }
            IsConnected = true;
            BuildFeatureViewModels();
            RefreshFirmwareTab();
            var known = RememberDevice(device);
            OnDesktopStateChanged();
            OnConnectedExtras(device, known);
            Status = $"Connected to {_headset!.Info?.ModelName ?? device.Name}";
            StartPolling();
            _ = FetchSonyAssetsAsync();
        }
        catch (Exception ex)
        {
            Status = "Connection failed.";
            AddLog("!!", ex.Message);
            await TearDownAsync();
            throw;
        }
        finally { IsBusy = false; }
    }

    private static bool IsDroppedLink(Exception ex) => ex is IOException or TimeoutException or System.Net.Sockets.SocketException
        or ObjectDisposedException or System.Runtime.InteropServices.COMException
        || ex.InnerException is { } inner && IsDroppedLink(inner)
        || ex.Message.Contains("aborted", StringComparison.OrdinalIgnoreCase)
        || ex.Message.Contains("protocol handshake", StringComparison.OrdinalIgnoreCase);

    private async Task ConnectOnceAsync(PairedDevice device)
    {
        Status = $"Connecting to {device.Name}…";
        AddLog("--", $"Connecting to {device.Name} ({device.AddressText})");
        _connection = await ConnectWithRetryAsync(device);
        var session = new MdrSession(_connection.Stream);
        session.FrameTraced += (outgoing, f) =>
        {
            if (f.Type == DataType.Ack && !ShowAcks) return;
            AddLog(outgoing ? "→" : "←", $"{TableName(f.Type)} {(f.Payload.Length > 0 ? Convert.ToHexString(f.Payload) : $"seq {f.Sequence}")}");
        };
        session.Disconnected += ex => _ui.BeginInvoke(() => OnLostConnection(ex));
        _headset = HeadsetFactory.Create(_connection.ServiceUuid == RfcommConnector.MdrServiceV1
            ? ProtocolGeneration.V1 : ProtocolGeneration.V2, session);
        _headset.AuxChannelFactory = (service, ct) => RfcommConnector.OpenServiceAsync(device, service, ct);
        _headset.AuxLeChannelsFactory = (pair, ct) => GattConnector.OpenUpdateChannelsAsync(device, pair, m => AddLog("ℹ", m), ct);
        _headset.ControlLinkIsLe = _connection is not RfcommConnection;
        _headset.UserNotice = (title, text) => _ui.BeginInvoke(() =>
        {
            AddLog("ℹ", text);
            Notification?.Invoke(title, text, false);
        });
        _headset.Log += msg => AddLog("ℹ", msg);
        _headset.Changed += what => _ui.BeginInvoke(() => OnHeadsetChanged(what));
        _headset.PromptRequested += p => _ui.BeginInvoke(() => ShowPrompt(p));
        _headset.QuickAccessTriggered += t => _ui.BeginInvoke(() => OnQuickAccessTriggered(t));
        session.Start();

        Status = $"Reading {device.Name}'s capabilities…";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await _headset.InitializeAsync(timeout.Token);
    }

    private async Task<IHeadsetLink> ConnectWithRetryAsync(PairedDevice device)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return await RfcommConnector.ConnectAsync(device, m => AddLog("ℹ", m)); }
            catch when (attempt < 3)
            {
                AddLog("ℹ", $"Attempt {attempt} failed, retrying in 2 s…");
                await Task.Delay(2000);
            }
            catch (Exception classic) when (Settings.BluetoothLeFallback)
            {
                AddLog("ℹ", $"Bluetooth Classic control link unavailable ({classic.Message.Split('\n')[0]}); trying Bluetooth LE…");
                try { return await GattConnector.ConnectAsync(device, m => AddLog("ℹ", m)); }
                catch (Exception le) { AddLog("ℹ", $"Bluetooth LE: {le.Message}"); }
                throw;
            }
        }
    }

    private async Task DisconnectAsync()
    {
        _reconnectCts?.Cancel();
        await TearDownAsync();
        Status = "Disconnected.";
    }

    private void OnLostConnection(Exception? ex)
    {
        if (!IsConnected) return;
        AddLog("!!", "Connection lost" + (ex != null ? $": {ex.Message}" : ""));
        var lost = SelectedDevice;
        _ = TearDownAsync();
        Status = "Connection to the headphones was lost.";
        if (Settings.AutoReconnect && lost != null) _ = App.Run(() => ReconnectAfterLossAsync(lost));
    }

    private async Task TearDownAsync()
    {
        _pollCts?.Cancel();
        if (IsConnected) History.Save();
        IsConnected = false;
        _activeRule = _candidate = null;
        if (_headset != null) { try { await _headset.DisposeAsync(); } catch { } }
        _headset = null;
        RefreshFirmwareTab();
        _connection?.Dispose();
        _connection = null;
        _sonyAnimePath = null;
        _sonyImagePath = null;
        ClearFeatureViewModels();
    }

    private void StartPolling()
    {
        _pollCts = new CancellationTokenSource();
        var ct = _pollCts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(60), ct); } catch { return; }
                try { if (_headset != null) await _headset.RefreshAsync(ct); } catch { }
            }
        }, ct);
    }

    private async Task PowerOffAsync()
    {
        if (MessageBox.Show("Turn the headphones off?", "SC Flow", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        await _headset!.PowerOffAsync();
    }

    public string ModelName => _headset?.Info?.ModelName ?? "";
    public string Firmware => _headset?.Info?.FirmwareVersion ?? "";
    public string ProtocolText => _headset?.Info is { } i ? $"MDR {i.Generation} · {i.ProtocolVersionText}" : "";
    public string Address => SelectedDevice?.AddressText ?? "";

    public string BatteryText
    {
        get
        {
            if (_headset?.Battery is not { } b) return "—";
            static string F(BatteryLevel l) => $"{l.Percent}%{(l.Charging ? " ⚡" : "")}";
            var parts = new List<string>();
            if (b.Single is { } s) parts.Add(F(s));
            if (b.Left is { } l) parts.Add($"L {F(l)}");
            if (b.Right is { } r) parts.Add($"R {F(r)}");
            if (b.Case is { } c) parts.Add($"Case {F(c)}");
            return parts.Count == 0 ? "—" : string.Join("   ", parts);
        }
    }

    public bool CanPowerOff => _headset?.CanPowerOff == true;
    public bool CanEnterPairingMode => _headset?.CanEnterPairingMode == true;

    private async Task PairingModeAsync()
    {
        await _headset!.EnterPairingModeAsync();
        Status = "Pairing mode is on. Pair the new device from its Bluetooth settings now.";
    }

    private NcAsmState _nc = new();
    private readonly DispatcherTimer _ambientDebounce;

    public bool HasNcAsm => _headset?.NcAsmCapability != null;
    public bool HasNcOption => _headset?.NcAsmCapability is { AmbientOnly: false };
    public bool HasAmbientOption => _headset?.NcAsmCapability is { NcOnly: false };
    public bool HasNcSs => _headset?.NcAsmCapability?.HasNcSs == true;
    public bool HasAmbientLevel => _headset?.NcAsmCapability?.HasAmbientLevel == true;
    public bool HasVoiceFocus => _headset?.NcAsmCapability?.HasVoiceFocus == true && HasAmbientOption;
    public bool HasNoiseAdaptive => _headset?.NcAsmCapability?.HasNoiseAdaptive == true;
    public bool HasNcModeSelect => _headset?.NcAsmCapability?.HasNcModeSelect == true;
    public int AmbientMin => _headset?.NcAsmCapability?.AmbientMin ?? 0;
    public int AmbientMax => _headset?.NcAsmCapability?.AmbientMax ?? 20;

    public bool ModeOff { get => _nc.Mode == NcAsmModeKind.Off; set { if (value) SetMode(NcAsmModeKind.Off); } }
    public bool ModeNc { get => _nc.Mode == NcAsmModeKind.NoiseCancelling && !IsWindNc; set { if (value) SetNc(wind: false); } }
    public bool ModeWind { get => _nc.Mode == NcAsmModeKind.NoiseCancelling && IsWindNc; set { if (value) SetNc(wind: true); } }
    public bool ModeAmbient { get => _nc.Mode == NcAsmModeKind.Ambient; set { if (value) SetMode(NcAsmModeKind.Ambient); } }
    public bool ModeNcSs { get => _nc.Mode == NcAsmModeKind.NcSs; set { if (value) SetMode(NcAsmModeKind.NcSs); } }

    public int AmbientLevel
    {
        get => _nc.AmbientLevel;
        set
        {
            if (_nc.AmbientLevel == value) return;
            _nc = _nc with { AmbientLevel = value };
            OnPropertyChanged();
            if (_nc.Mode == NcAsmModeKind.Ambient || !HasNcOption) { _ambientDebounce.Stop(); _ambientDebounce.Start(); }
        }
    }

    public bool VoiceFocus { get => _nc.VoiceFocus; set { if (_nc.VoiceFocus != value) PushNc(_nc with { VoiceFocus = value }); } }
    public bool NoiseAdaptive { get => _nc.NoiseAdaptive; set { if (_nc.NoiseAdaptive != value) PushNc(_nc with { NoiseAdaptive = value }); } }

    public IReadOnlyList<Choice> SensitivityOptions { get; } = [new(0, "Standard"), new(1, "High"), new(2, "Low")];
    public Choice? Sensitivity
    {
        get => SensitivityOptions.FirstOrDefault(o => o.Value == _nc.NoiseAdaptiveSensitivity);
        set { if (value != null && value.Value != _nc.NoiseAdaptiveSensitivity) PushNc(_nc with { NoiseAdaptiveSensitivity = value.Value }); }
    }

    public bool HasWindOption => HasNcModeSelect && HasNcOption;
    public bool HasAutoWind => _headset?.NcAsmCapability?.HasAutoNc == true && HasNcOption;
    private bool IsWindNc => HasWindOption && _nc.NcValue == 0x01;
    private bool IsAutoWind => HasAutoWind && _nc.NcValue is 0x03 or 0x04 or 0x05;

    public bool AutoWindReduction
    {
        get => IsAutoWind;
        set
        {
            if (value == IsAutoWind) return;
            PushNc(_nc with { Mode = NcAsmModeKind.NoiseCancelling, NcValue = value ? (byte)0x03 : (byte)0x02 });
        }
    }

    private void SetNc(bool wind)
    {
        var target = WithNc(wind);
        if (target != _nc) PushNc(target);
    }

    private NcAsmState WithNc(bool wind)
    {
        byte v = wind ? (byte)0x01 : IsAutoWind ? (byte)0x03 : (byte)0x02;
        if (!HasNcModeSelect) v = _nc.NcValue;
        if (_nc.Mode == NcAsmModeKind.NoiseCancelling && (_nc.NcValue == v || (!wind && !IsWindNc))) return _nc;
        return _nc with { Mode = NcAsmModeKind.NoiseCancelling, NcValue = v };
    }

    private void SetMode(NcAsmModeKind mode)
    {
        if (_nc.Mode == mode) return;
        PushNc(_nc with { Mode = mode });
    }

    private void PushNc(NcAsmState s)
    {
        _nc = s;
        RaiseNc();
        History.Today.NoiseControlChanges++;
        _ = App.Run(() => _headset!.SetNcAsmAsync(s));
    }

    private void FlushAmbient()
    {
        _ambientDebounce.Stop();
        var s = _nc.Mode == NcAsmModeKind.Off && !HasNcOption ? _nc with { Mode = NcAsmModeKind.Ambient } : _nc;
        _ = App.Run(() => _headset!.SetNcAsmAsync(s));
    }

    private void RaiseNc()
    {
        foreach (var n in new[] { nameof(ModeOff), nameof(ModeNc), nameof(ModeWind), nameof(ModeAmbient), nameof(ModeNcSs), nameof(AmbientLevel),
                     nameof(VoiceFocus), nameof(NoiseAdaptive), nameof(Sensitivity), nameof(AutoWindReduction), nameof(NoiseVisual) })
            OnPropertyChanged(n);
    }

    private readonly DispatcherTimer _eqDebounce;
    private bool _loadingEq;
    public bool HasEq => _headset?.EqCapability is { BandCount: > 0 };
    public bool HasClearBass => _headset?.EqCapability?.ClearBassMin != null;
    public ObservableCollection<EqPreset> EqPresets { get; } = new();
    public ObservableCollection<EqBandViewModel> EqBands { get; } = new();
    public int ClearBassMin => _headset?.EqCapability?.ClearBassMin ?? -10;
    public int ClearBassMax => _headset?.EqCapability?.ClearBassMax ?? 10;

    public EqPreset? SelectedPreset
    {
        get => EqPresets.FirstOrDefault(p => p.Id == _headset?.Eq?.PresetId);
        set
        {
            if (value == null || _loadingEq || value.Id == _headset?.Eq?.PresetId) return;
            History.Today.EqChanges++;
            _ = App.Run(() => _headset!.SetEqPresetAsync(value.Id));
        }
    }

    private int _clearBass;
    public int ClearBass
    {
        get => _clearBass;
        set
        {
            if (!Set(ref _clearBass, value) || _loadingEq) return;
            OnPropertyChanged(nameof(ClearBassDisplay));
            _eqDebounce.Stop(); _eqDebounce.Start();
        }
    }
    public string ClearBassDisplay => _clearBass > 0 ? $"+{_clearBass}" : _clearBass.ToString();

    private int EqCenter => ((_headset?.EqCapability?.LevelSteps ?? 21) - 1) / 2;

    private void OnBandChanged(int index, int value)
    {
        if (_loadingEq) return;
        _eqDebounce.Stop(); _eqDebounce.Start();
    }

    private void FlushEq()
    {
        _eqDebounce.Stop();
        if (_headset == null) return;
        var eq = _headset.Eq;
        var levels = EqBands.Select(b => b.Value + EqCenter).ToList();
        bool bandsChanged = eq == null || !levels.SequenceEqual(eq.BandLevels);
        bool ebbChanged = HasClearBass && eq?.ClearBass != _clearBass;
        if (bandsChanged || ebbChanged) History.Today.EqChanges++;
        if (bandsChanged && levels.Count > 0) _ = App.Run(() => _headset.SetEqBandsAsync(levels));
        if (ebbChanged) _ = App.Run(() => _headset.SetClearBassAsync(_clearBass));
    }

    private void LoadEq()
    {
        if (_headset?.Eq is not { } eq) return;
        _loadingEq = true;
        try
        {
            for (int i = 0; i < EqBands.Count && i < eq.BandLevels.Count; i++) EqBands[i].Load(eq.BandLevels[i] - EqCenter);
            if (eq.ClearBass is { } cb) { _clearBass = cb; OnPropertyChanged(nameof(ClearBass)); OnPropertyChanged(nameof(ClearBassDisplay)); }
            OnPropertyChanged(nameof(SelectedPreset));
        }
        finally { _loadingEq = false; }
    }

    public ObservableCollection<SettingGroup> SettingGroups { get; } = new();
    private readonly List<ISettingItem> _settingItems = new();
    private int _settingShape = -1;
    public bool HasSettings => _settingItems.Count > 0;

    private static readonly string[] CategoryOrder =
    [
        "Status", "Sound", "Sound effects", "Equalizer", "Noise control", "Adaptive Sound Control", "NC Optimizer",
        "Speak-to-Chat", "Controls", "Touch & button customization", "Quick access", "Voice assistant", "Calls",
        "Voice guidance", "Connections", "LE Audio", "Auracast", "Safe listening", "Wearing", "Fit", "Training mode",
        "Party", "Lighting", "Power", "Headset menu settings", "Maintenance", "Firmware update",
    ];

    private int SettingShape(Headset h) =>
        HashCode.Combine(h.Toggles.Count, h.Choices.Count, h.Sliders.Count, h.Actions.Count, h.Infos.Count, h.GeneralSettings.Count,
            h.LayoutRevision);

    private void BuildSettings()
    {
        var h = _headset!;
        _settingItems.Clear();
        foreach (var i in h.Infos.ToArray()) _settingItems.Add(new InfoViewModel(i));
        foreach (var t in h.Toggles.ToArray()) _settingItems.Add(new ToggleViewModel(h, t));
        foreach (var c in h.Choices.ToArray()) _settingItems.Add(new ChoiceViewModel(h, c));
        foreach (var sl in h.Sliders.ToArray()) _settingItems.Add(new SliderViewModel(h, sl));
        foreach (var a in h.Actions.ToArray()) _settingItems.Add(new ActionViewModel(h, a));
        foreach (var g in h.GeneralSettings.ToArray()) _settingItems.Add(new GeneralSettingViewModel(h, g));
        _settingShape = SettingShape(h);
        BuildQuickAccessSlots();

        SettingGroups.Clear();
        foreach (var grp in SettingsForDisplay().GroupBy(i => i.Category)
                     .OrderBy(g => Array.IndexOf(CategoryOrder, g.Key) is var k && k >= 0 ? k : CategoryOrder.Length)
                     .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
            SettingGroups.Add(new SettingGroup(Services.SettingHelp.Category(grp.Key), grp.ToList()));
        OnPropertyChanged(nameof(HasSettings));
        OnPropertyChanged(nameof(NoSettings));
    }

    public ObservableCollection<PeerViewModel> Peers { get; } = new();
    public bool CanManageDevices => _headset?.CanManageDevices == true;
    public bool NoDeviceManagement => IsConnected && !CanManageDevices;
    public string DeviceLimitsText => _headset is { MaxPairedDevices: > 0 } h
        ? $"Up to {h.MaxPairedDevices} devices, {h.MaxConnectedDevices} connected at once." : "";
    public RelayCommand RefreshPeersCommand { get; }
    public string PeersNote => _headset?.RestrictionFor("peers") ?? "";
    public bool HasPeersNote => PeersNote.Length > 0;

    private void LoadPeers()
    {
        Peers.Clear();
        if (_headset == null) return;
        foreach (var d in _headset.PairedDevices.ToArray().OrderByDescending(d => d.Connected).ThenBy(d => d.Name))
            Peers.Add(new PeerViewModel(_headset, d));
        OnPropertyChanged(nameof(CanManageDevices));
        OnPropertyChanged(nameof(NoDeviceManagement));
        OnPropertyChanged(nameof(DeviceLimitsText));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private void ShowPrompt(HeadsetPrompt p)
    {
        if (!p.AskYesNo)
        {
            MessageBox.Show(p.Message, p.Title, MessageBoxButton.OK, MessageBoxImage.Information);
            if (p.Respond != null) _ = App.Run(() => p.Respond(true, CancellationToken.None));
            return;
        }
        bool yes = MessageBox.Show(p.Message, p.Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        if (p.Respond != null) _ = App.Run(() => p.Respond(yes, CancellationToken.None));
    }

    private readonly DispatcherTimer _volumeDebounce;
    private int _volume;
    public bool HasPlayback => _headset?.Playback != null || _headset?.Volume != null;
    public bool HasVolume => _headset?.Volume != null;
    public int VolumeMax => _headset?.Volume?.Max ?? 30;
    public int Volume
    {
        get => _volume;
        set
        {
            if (!Set(ref _volume, value)) return;
            _volumeChangedAt = Environment.TickCount64;
            if (!_volumeDebounce.IsEnabled) _volumeDebounce.Start();
        }
    }
    private long _volumeChangedAt = -VolumeSettleMs;
    private bool _volumeSending;
    private const int VolumeSettleMs = 700;

    private bool IsVolumeChanging => _volumeSending || _volumeDebounce.IsEnabled || Environment.TickCount64 - _volumeChangedAt < VolumeSettleMs;

    private async void FlushVolume()
    {
        if (_volumeSending) return;
        _volumeDebounce.Stop();
        if (_headset is not { Volume: not null } headset) return;
        _volumeSending = true;
        try { await App.Run(() => headset.SetVolumeAsync(_volume)); }
        finally { _volumeSending = false; }
    }
    public string TrackTitle => _headset?.Playback?.Track is { Length: > 0 } t ? t : "Nothing playing";
    public string TrackDetail => _headset?.Playback is { } p ? string.Join(" — ", new[] { p.Artist, p.Album }.Where(s => s.Length > 0)) : "";
    public string PlaybackStatus => _headset?.Playback?.Status ?? "";

    public ObservableCollection<FunctionRow> Functions { get; } = new();
    public ObservableCollection<LogRow> Log { get; } = new();
    public bool ShowAcks { get; set; }
    public IReadOnlyList<string> RawTables { get; } = ["Table 1 (0x0C)", "Table 2 (0x0E)"];
    public int RawTable { get; set; }
    private string _rawHex = "";
    public string RawHex { get => _rawHex; set => Set(ref _rawHex, value); }

    private async Task SendRawAsync()
    {
        var hex = new string(RawHex.Where(Uri.IsHexDigit).ToArray());
        if (hex.Length == 0 || hex.Length % 2 != 0) throw new FormatException("Enter an even number of hex digits, e.g. 22 00");
        var bytes = Convert.FromHexString(hex);
        await _headset!.SendRawAsync(RawTable + 1, bytes);
    }

    private void AddLog(string dir, string text)
    {
        Services.DiagnosticLog.Write(dir, text);
        AddLogRow(dir, text);
    }

    private void AddLogRow(string dir, string text) => _ui.BeginInvoke(() =>
    {
        Log.Add(new LogRow(DateTime.Now, dir, text));
        while (Log.Count > 2000) Log.RemoveAt(0);
    });

    private static string TableName(DataType t) => t switch
    {
        DataType.DataMdr => "T1",
        DataType.DataMdrNo2 => "T2",
        DataType.Ack => "ACK",
        _ => t.ToString(),
    };

    private void BuildFeatureViewModels()
    {
        var h = _headset!;
        _nc = h.NcAsm ?? new NcAsmState();

        EqPresets.Clear();
        EqBands.Clear();
        if (h.EqCapability is { } eq)
        {
            foreach (var p in eq.Presets) EqPresets.Add(p);
            int half = (eq.LevelSteps - 1) / 2;
            for (int i = 0; i < eq.BandCount; i++)
            {
                var label = i < eq.Bands.Count ? eq.Bands[i].Label : $"Band {i + 1}";
                EqBands.Add(new EqBandViewModel(i, label, -half, eq.LevelSteps - 1 - half, OnBandChanged));
            }
        }
        LoadEq();

        BuildSettings();
        LoadPeers();

        _volume = h.Volume?.Value ?? 0;

        Functions.Clear();
        foreach (var (table, fn, name) in h.SupportedFunctions)
            Functions.Add(new FunctionRow($"T{table}", $"0x{fn:X2}", Protocol.Device.Labels.Humanize(name)));

        RaiseAll();
    }

    private void ClearFeatureViewModels()
    {
        UsbFolders.Clear(); UsbFiles.Clear(); EqPresets.Clear(); EqBands.Clear(); SettingGroups.Clear(); _settingItems.Clear(); Peers.Clear(); Functions.Clear();
        ClearQuickAccessSlots();
        RaiseAll();
    }

    private void OnHeadsetChanged(string what)
    {
        if (_headset == null) return;
        if (IsConnected && SettingShape(_headset) != _settingShape) BuildSettings();
        switch (what)
        {
            case nameof(Headset.NcAsm):
                if (_headset?.NcAsm is { } s) { _nc = s; RaiseNc(); }
                break;
            case nameof(Headset.Eq):
                LoadEq();
                break;
            case nameof(Headset.Volume) when IsVolumeChanging:
                break;
            case nameof(Headset.Volume):
                _volume = _headset?.Volume?.Value ?? 0;
                OnPropertyChanged(nameof(Volume));
                break;
            case nameof(Headset.GeneralSettings):
                foreach (var vm in _settingItems.OfType<GeneralSettingViewModel>())
                    if (_headset?.GeneralSettings.FirstOrDefault(g => g.InquiredType == vm.Type) is { } g) vm.Update(g);
                break;
            case nameof(Headset.PairedDevices):
                LoadPeers();
                break;
            default:
                foreach (var i in _settingItems) i.Refresh();
                foreach (var q in QuickAccessSlots) q.Refresh();
                break;
        }
        OnFirmwareInfoChanged();
        OnPropertyChanged(nameof(BatteryText));
        OnPropertyChanged(nameof(TrackTitle));
        OnPropertyChanged(nameof(TrackDetail));
        OnPropertyChanged(nameof(PlaybackStatus));
        OnPropertyChanged(nameof(PeersNote));
        OnPropertyChanged(nameof(HasPeersNote));
        OnPropertyChanged(nameof(ModelName));
        OnPropertyChanged(nameof(Firmware));
        OnDesktopStateChanged();
    }

    private void RaiseAll() => OnPropertyChanged(string.Empty);
}

