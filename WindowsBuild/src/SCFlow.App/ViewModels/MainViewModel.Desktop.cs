using System.Collections.ObjectModel;
using System.Windows;
using SCFlow.App.Bluetooth;
using SCFlow.App.Services;
using SCFlow.Protocol.Device;
using Windows.Devices.Bluetooth;

namespace SCFlow.App.ViewModels;

public sealed partial class MainViewModel
{
    private static AppSettings Settings => AppSettings.Current;

    public event Action<string, string, bool>? Notification;

    public NcAsmModeKind CurrentNcMode => _nc.Mode;

    public string NoiseControlText => !HasNcAsm ? "" : _nc.Mode switch
    {
        NcAsmModeKind.NoiseCancelling when IsWindNc => "Wind noise reduction",
        NcAsmModeKind.NoiseCancelling when IsAutoWind => "Noise cancelling (auto wind reduction)",
        NcAsmModeKind.NoiseCancelling => "Noise cancelling",
        NcAsmModeKind.Ambient => $"Ambient sound{(HasAmbientLevel ? $" {_nc.AmbientLevel}" : "")}",
        NcAsmModeKind.NcSs => "Noise cancelling (stable)",
        _ => "Noise control off",
    };

    public bool IsWindNoiseReduction => ModeWind;

    public void SetNoiseControl(NcAsmModeKind mode, bool wind = false)
    {
        if (!IsConnected || !HasNcAsm) return;
        if (mode == NcAsmModeKind.NoiseCancelling) SetNc(wind);
        else SetMode(mode);
    }

    public void CycleNoiseControl()
    {
        if (!IsConnected || !HasNcAsm) return;
        var order = new List<(NcAsmModeKind Mode, bool Wind)>();
        if (HasNcOption) order.Add((NcAsmModeKind.NoiseCancelling, false));
        if (HasWindOption) order.Add((NcAsmModeKind.NoiseCancelling, true));
        if (HasAmbientOption) order.Add((NcAsmModeKind.Ambient, false));
        order.Add((NcAsmModeKind.Off, false));
        int i = order.IndexOf((_nc.Mode, _nc.Mode == NcAsmModeKind.NoiseCancelling && IsWindNc));
        var next = order[(i + 1) % order.Count];
        SetNoiseControl(next.Mode, next.Wind);
        Announce(ModelName, NoiseControlText);
    }

    public int? LowestBattery => _headset?.Battery is { } b
        ? new[] { b.Single, b.Left, b.Right }.Where(l => l != null).Select(l => l!.Percent).DefaultIfEmpty(-1).Min() is var m && m >= 0 ? m : null
        : null;

    public bool IsCharging => _headset?.Battery is { } b && new[] { b.Single, b.Left, b.Right }.Any(l => l?.Charging == true);

    private int _lastBatteryAlert = 101;

    private void CheckBattery()
    {
        if (LowestBattery is not { } pct) return;
        if (IsCharging || pct > Settings.LowBatteryThreshold + 5) { _lastBatteryAlert = 101; return; }
        if (!Settings.LowBatteryAlerts) return;
        int step = pct <= 5 ? 5 : pct <= 10 ? 10 : pct <= Settings.LowBatteryThreshold ? Settings.LowBatteryThreshold : 101;
        if (step >= _lastBatteryAlert || step == 101) return;
        _lastBatteryAlert = step;
        Notification?.Invoke($"{ModelName}: battery low", $"{pct}% left. Charge your headphones soon.", true);
    }

    private void OnDesktopStateChanged()
    {
        OnPropertyChanged(nameof(NoiseControlText));
        OnPropertyChanged(nameof(CurrentNcMode));
        OnPropertyChanged(nameof(LowestBattery));
        OnPropertyChanged(nameof(IsCharging));
        OnPropertyChanged(nameof(UsbStatus));
        RaiseHeader();
        CheckBattery();
    }

    public ObservableCollection<Profile> Profiles { get; } = new(Settings.Profiles);
    private string _newProfileName = "";
    public string NewProfileName { get => _newProfileName; set => Set(ref _newProfileName, value); }

    public RelayCommand SaveProfileCommand => _saveProfile ??= new RelayCommand(() =>
    {
        SaveProfile(NewProfileName.Trim());
        NewProfileName = "";
        return Task.CompletedTask;
    }, () => IsConnected && NewProfileName.Trim().Length > 0);
    private RelayCommand? _saveProfile;

    public RelayCommand ApplyProfileCommand => _applyProfile ??= new RelayCommand(p => ApplyProfileAsync((Profile)p!), _ => IsConnected);
    private RelayCommand? _applyProfile;

    public RelayCommand DeleteProfileCommand => _deleteProfile ??= new RelayCommand(p =>
    {
        var profile = (Profile)p!;
        if (MessageBox.Show($"Delete the profile \"{profile.Name}\"?", "SC Flow", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            Profiles.Remove(profile);
            SaveProfiles();
        }
        return Task.CompletedTask;
    });
    private RelayCommand? _deleteProfile;

    public RelayCommand MoveProfileUpCommand => _moveUp ??= new RelayCommand(p =>
    {
        int i = Profiles.IndexOf((Profile)p!);
        if (i > 0) { Profiles.Move(i, i - 1); SaveProfiles(); }
        return Task.CompletedTask;
    });
    private RelayCommand? _moveUp;

    private void SaveProfile(string name)
    {
        var h = _headset!;
        var p = new Profile
        {
            Name = name,
            Model = ModelName,
            Nc = h.NcAsmCapability != null ? _nc : null,
            EqPreset = h.Eq?.PresetId,
            EqBands = h.Eq?.BandLevels.ToArray(),
            ClearBass = h.Eq?.ClearBass,
        };
        foreach (var t in h.Toggles.ToArray().Where(t => Profile.Categories.Contains(t.Category))) p.Toggles[t.Key] = t.Value;
        foreach (var c in h.Choices.ToArray().Where(c => Profile.Categories.Contains(c.Category))) p.Choices[c.Key] = c.Value;
        foreach (var s in h.Sliders.ToArray().Where(s => Profile.Categories.Contains(s.Category))) p.Sliders[s.Key] = s.Value;

        int existing = Profiles.ToList().FindIndex(x => string.Equals(x.Name, name, StringComparison.CurrentCultureIgnoreCase));
        if (existing >= 0) Profiles[existing] = p; else Profiles.Add(p);
        SaveProfiles();
        Status = $"Saved profile \"{name}\".";
    }

    private void SaveProfiles()
    {
        Settings.Profiles = Profiles.ToList();
        Settings.Save();
    }

    public void ApplyProfileByNumber(int number)
    {
        if (number >= 1 && number <= Profiles.Count && IsConnected)
            _ = App.Run(() => ApplyProfileAsync(Profiles[number - 1]));
    }

    public async Task ApplyProfileAsync(Profile p)
    {
        var h = _headset ?? throw new InvalidOperationException("Connect your headphones first.");
        bool sameModel = string.Equals(p.Model, ModelName, StringComparison.OrdinalIgnoreCase);
        int changed = 0;

        if (p.Nc is { } nc && h.NcAsmCapability != null)
        {
            var target = sameModel ? nc : _nc with { Mode = nc.Mode };
            if (target != _nc) { _nc = target; RaiseNc(); await h.SetNcAsmAsync(target); changed++; }
        }
        if (sameModel && h.EqCapability != null && p.EqPreset is { } preset)
        {
            bool custom = preset is 0xA0 or >= 0xA1 and <= 0xA5;
            if (h.Eq?.PresetId != preset && !custom) { await h.SetEqPresetAsync(preset); changed++; }
            else if (custom && p.EqBands is { Length: > 0 } bands && !(h.Eq?.BandLevels.SequenceEqual(bands) ?? false))
            { await h.SetEqBandsAsync(bands); changed++; }
        }
        if (sameModel && p.ClearBass is { } cb && h.EqCapability?.ClearBassMin != null && h.Eq?.ClearBass != cb)
        { await h.SetClearBassAsync(cb); changed++; }

        foreach (var (key, on) in p.Toggles)
            if (h.Toggles.Find(t => t.Key == key) is { Enabled: true } t && t.Value != on)
            { t.Value = on; await h.SetToggleAsync(t, on); changed++; }
        foreach (var (key, v) in p.Choices)
            if (h.Choices.Find(c => c.Key == key) is { Enabled: true } c && c.Value != v && c.Options.Any(o => o.Value == v))
            { c.Value = v; await h.SetChoiceAsync(c, v); changed++; }
        foreach (var (key, v) in p.Sliders)
            if (h.Sliders.Find(s => s.Key == key) is { Enabled: true } s && s.Value != v && v >= s.Min && v <= s.Max)
            { s.Value = v; await h.SetSliderAsync(s, v); changed++; }

        LoadEq();
        foreach (var i in _settingItems) i.Refresh();
        OnDesktopStateChanged();
        Status = changed == 0 ? $"Profile \"{p.Name}\" already matches." : $"Applied profile \"{p.Name}\" ({changed} change{(changed == 1 ? "" : "s")}).";
        History.Today.ProfilesApplied++;
        Announce("Profile", p.Name);
    }

    public string? AutoConnectTargetName => Settings.LastDeviceName;
    private readonly Dictionary<string, BluetoothDevice> _watchedDevices = new();

    private KnownDevice RememberDevice(PairedDevice device)
    {
        Settings.LastDeviceId = device.Id;
        Settings.LastDeviceName = device.Name;
        var known = NoteKnownDevice(device);
        Settings.Save();
        OnPropertyChanged(nameof(AutoConnectTargetName));
        _ = WatchKnownDevicesAsync();
        return known;
    }

    public async Task StartAutoConnectAsync()
    {
        await WatchKnownDevicesAsync();
        var ids = new[] { Settings.LastDeviceId }.Concat(Settings.KnownDevices.OrderByDescending(k => k.LastConnected).Select(k => k.Id));
        if (Settings.AutoConnect && ids.Select(id => Devices.FirstOrDefault(x => x.Id == id)).FirstOrDefault(x => x is { IsConnected: true }) is { } d)
        {
            SelectedDevice = d;
            await ConnectQuietlyAsync();
        }
    }

    public async Task ConnectToLastAsync()
    {
        if (IsConnected || IsBusy) return;
        if (Devices.Count == 0) await RefreshDevicesAsync();
        if (Settings.LastDeviceId is { } id && Devices.FirstOrDefault(d => d.Id == id) is { } d) SelectedDevice = d;
        if (SelectedDevice == null) throw new InvalidOperationException("Pick your headphones in SC Flow first.");
        await ConnectAsync();
    }

    private async Task ConnectQuietlyAsync()
    {
        try
        {
            await ConnectAsync();
            Notification?.Invoke("SC Flow", $"Connected to {ModelName}" + (LowestBattery is { } b ? $" · {b}% battery" : ""), false);
        }
        catch (Exception ex) { AddLog("ℹ", $"Auto-connect failed: {ex.Message}"); }
    }

    private async Task WatchKnownDevicesAsync()
    {
        var ids = Settings.KnownDevices.Select(k => k.Id).ToList();
        if (Settings.LastDeviceId is { } last && !ids.Contains(last)) ids.Add(last);
        foreach (var id in ids)
        {
            if (_watchedDevices.ContainsKey(id)) continue;
            try
            {
                var watched = await BluetoothDevice.FromIdAsync(id);
                if (watched == null || !_watchedDevices.TryAdd(id, watched)) { watched?.Dispose(); continue; }
                watched.ConnectionStatusChanged += (dev, _) =>
                {
                    if (dev.ConnectionStatus != BluetoothConnectionStatus.Connected)
                    {
                        _ui.BeginInvoke(() => _bluetoothDropped.Add(id));
                        return;
                    }
                    _ui.BeginInvoke(async () =>
                    {
                        if (!Settings.AutoConnect || IsConnected || IsBusy) return;
                        await Task.Delay(TimeSpan.FromSeconds(4));
                        if (IsConnected || IsBusy) return;
                        await RefreshDevicesAsync();
                        if (Devices.FirstOrDefault(d => d.Id == dev.DeviceId) is not { } d) return;
                        SelectedDevice = d;
                        AddLog("ℹ", $"{d.Name} turned on: connecting automatically");
                        await ConnectQuietlyAsync();
                    });
                };
            }
            catch (Exception ex) { AddLog("ℹ", $"Can't watch a remembered headset for auto-connect: {ex.Message}"); }
        }
    }

    public bool AutoConnect { get => Settings.AutoConnect; set { Settings.AutoConnect = value; Settings.Save(); OnPropertyChanged(); } }
    public bool CloseToTray { get => Settings.CloseToTray; set { Settings.CloseToTray = value; Settings.Save(); OnPropertyChanged(); } }
    public bool StartMinimized { get => Settings.StartMinimized; set { Settings.StartMinimized = value; Settings.Save(); OnPropertyChanged(); } }
    public bool LowBatteryAlerts { get => Settings.LowBatteryAlerts; set { Settings.LowBatteryAlerts = value; Settings.Save(); OnPropertyChanged(); } }
    public IReadOnlyList<int> ThresholdOptions { get; } = [10, 15, 20, 25, 30, 40, 50];
    public int LowBatteryThreshold
    {
        get => Settings.LowBatteryThreshold;
        set { Settings.LowBatteryThreshold = value; Settings.Save(); _lastBatteryAlert = 101; OnPropertyChanged(); }
    }

    public bool StartWithWindows
    {
        get => Settings.StartWithWindows;
        set
        {
            try
            {
                StartupRegistration.Apply(value);
                Settings.StartWithWindows = value;
                Settings.Save();
            }
            catch (Exception ex) { App.ReportError(ex); }
            OnPropertyChanged();
        }
    }

    public event Action<bool>? HotkeysToggled;
    public bool HotkeysEnabled
    {
        get => Settings.HotkeysEnabled;
        set { Settings.HotkeysEnabled = value; Settings.Save(); HotkeysToggled?.Invoke(value); OnPropertyChanged(); }
    }

    private string _hotkeyStatus = "";
    public string HotkeyStatus { get => _hotkeyStatus; set => Set(ref _hotkeyStatus, value); }
}
