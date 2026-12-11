using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using SCFlow.App.Bluetooth;
using SCFlow.App.Services;
using SCFlow.Protocol.Audio;
using SCFlow.Protocol.Device;

namespace SCFlow.App.ViewModels;

public sealed partial class MainViewModel
{
    private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true };

    public ObservableCollection<EqCurve> EqCurves { get; } = new(Settings.EqCurves);
    private EqCurve? _selectedEqCurve;
    public EqCurve? SelectedEqCurve { get => _selectedEqCurve; set => Set(ref _selectedEqCurve, value); }
    private string _newEqCurveName = "";
    public string NewEqCurveName { get => _newEqCurveName; set => Set(ref _newEqCurveName, value); }

    private void SaveEqCurves()
    {
        Settings.EqCurves = EqCurves.ToList();
        Settings.Save();
    }

    private void AddEqCurve(EqCurve curve)
    {
        int existing = EqCurves.ToList().FindIndex(c => string.Equals(c.Name, curve.Name, StringComparison.CurrentCultureIgnoreCase));
        if (existing >= 0) EqCurves[existing] = curve; else EqCurves.Add(curve);
        SelectedEqCurve = curve;
        SaveEqCurves();
    }

    public RelayCommand SaveEqCurveCommand => _saveEqCurve ??= new RelayCommand(() =>
    {
        string name = NewEqCurveName.Trim();
        AddEqCurve(new EqCurve { Name = name, Bands = EqBands.Select(b => b.Value).ToArray(), ClearBass = HasClearBass ? ClearBass : null });
        NewEqCurveName = "";
        Status = $"Saved equalizer curve \"{name}\".";
        return Task.CompletedTask;
    }, () => IsConnected && HasEq && NewEqCurveName.Trim().Length > 0);
    private RelayCommand? _saveEqCurve;

    public RelayCommand ApplyEqCurveCommand => _applyEqCurve ??= new RelayCommand(() =>
    {
        ApplyEqCurve(SelectedEqCurve!);
        return Task.CompletedTask;
    }, () => IsConnected && HasEq && SelectedEqCurve != null);
    private RelayCommand? _applyEqCurve;

    public RelayCommand DeleteEqCurveCommand => _deleteEqCurve ??= new RelayCommand(() =>
    {
        var curve = SelectedEqCurve!;
        if (MessageBox.Show($"Delete the saved curve \"{curve.Name}\"?", "SC Flow", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return Task.CompletedTask;
        EqCurves.Remove(curve);
        SelectedEqCurve = null;
        SaveEqCurves();
        return Task.CompletedTask;
    }, () => SelectedEqCurve != null);
    private RelayCommand? _deleteEqCurve;

    internal void ApplyEqCurve(EqCurve curve)
    {
        if (!IsConnected || !HasEq) throw new InvalidOperationException("Connect headphones with an adjustable equalizer first.");
        if (curve.Bands.Length != EqBands.Count)
            throw new InvalidOperationException($"\"{curve.Name}\" has {curve.Bands.Length} bands; these headphones have {EqBands.Count}.");
        for (int i = 0; i < EqBands.Count; i++) EqBands[i].Load(Math.Clamp(curve.Bands[i], EqBands[i].Min, EqBands[i].Max));
        if (curve.ClearBass is { } cb && HasClearBass)
        {
            _clearBass = Math.Clamp(cb, ClearBassMin, ClearBassMax);
            OnPropertyChanged(nameof(ClearBass));
            OnPropertyChanged(nameof(ClearBassDisplay));
        }
        FlushEq();
        Status = $"Applied equalizer curve \"{curve.Name}\".";
    }

    public RelayCommand ImportEqCurveCommand => _importEqCurve ??= new RelayCommand(() =>
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import an equalizer curve",
            Filter = "Equalizer curves (SC Flow .json, AutoEQ / Equalizer APO .txt)|*.json;*.txt|All files|*.*",
        };
        if (dialog.ShowDialog() != true) return Task.CompletedTask;
        string text = File.ReadAllText(dialog.FileName);
        string name = Path.GetFileNameWithoutExtension(dialog.FileName).Replace(" ParametricEQ", "").Replace(" GraphicEQ", "").Trim();

        if (text.TrimStart().StartsWith('{'))
        {
            var curve = JsonSerializer.Deserialize<EqCurve>(text) ?? throw new InvalidDataException("That file holds no equalizer curve.");
            if (curve.Bands.Length == 0) throw new InvalidDataException("That file holds no equalizer curve.");
            if (curve.Name.Length == 0) curve.Name = name;
            AddEqCurve(curve);
            Status = $"Imported \"{curve.Name}\". Press Apply to use it.";
            return Task.CompletedTask;
        }

        if (!IsConnected || !HasEq) throw new InvalidOperationException("Connect your headphones first: the curve is fitted to their equalizer bands.");
        var hz = EqBands.Select(b => EqImport.ParseBandHz(b.Label)).ToList();
        if (hz.Any(f => f == null)) throw new InvalidOperationException("These headphones don't say which frequencies their bands cover, so a curve can't be fitted.");
        var bands = EqImport.ToBands(text, hz.Select(f => f!.Value).ToList(), EqBands[0].Min, EqBands[0].Max)
                    ?? throw new InvalidDataException("No equalizer filters found. Use an AutoEQ \"ParametricEQ.txt\" or \"GraphicEQ.txt\" file.");
        AddEqCurve(new EqCurve { Name = name, Bands = bands });
        Status = $"Imported \"{name}\" and fitted it to {bands.Length} bands ({string.Join(" ", bands.Select(b => b > 0 ? $"+{b}" : b.ToString()))}). Press Apply to use it.";
        return Task.CompletedTask;
    });
    private RelayCommand? _importEqCurve;

    public RelayCommand ExportEqCurveCommand => _exportEqCurve ??= new RelayCommand(() =>
    {
        var curve = SelectedEqCurve!;
        var dialog = new SaveFileDialog { Title = "Export equalizer curve", Filter = "SC Flow equalizer curve|*.json", FileName = curve.Name + ".json" };
        if (dialog.ShowDialog() == true) File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(curve, PrettyJson));
        return Task.CompletedTask;
    }, () => SelectedEqCurve != null);
    private RelayCommand? _exportEqCurve;

    public RelayCommand ExportSettingsCommand => _exportSettings ??= new RelayCommand(() =>
    {
        var dialog = new SaveFileDialog
        {
            Title = "Back up SC Flow settings", Filter = "SC Flow settings|*.json", FileName = $"SCFlow settings {DateTime.Now:yyyy-MM-dd}.json",
        };
        if (dialog.ShowDialog() != true) return Task.CompletedTask;
        Settings.Save();
        File.Copy(AppSettings.FilePath, dialog.FileName, overwrite: true);
        Status = "Settings backed up: profiles, rules, equalizer curves, shortcuts and options.";
        return Task.CompletedTask;
    });
    private RelayCommand? _exportSettings;

    public RelayCommand ImportSettingsCommand => _importSettings ??= new RelayCommand(() =>
    {
        var dialog = new OpenFileDialog { Title = "Restore SC Flow settings", Filter = "SC Flow settings|*.json|All files|*.*" };
        if (dialog.ShowDialog() != true) return Task.CompletedTask;
        string text = File.ReadAllText(dialog.FileName);
        if (JsonSerializer.Deserialize<AppSettings>(text) == null) throw new InvalidDataException("That is not an SC Flow settings file.");
        if (MessageBox.Show("Replace all current SC Flow settings (profiles, rules, equalizer curves, shortcuts and options) with this backup?\n\n" +
                            "SC Flow will restart.", "SC Flow", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return Task.CompletedTask;

        Directory.CreateDirectory(AppSettings.Folder);
        File.WriteAllText(AppSettings.FilePath, text);
        AppSettings.SuppressSave = true;
        if (Environment.ProcessPath is { } exe) Process.Start(new ProcessStartInfo(exe, "--restart") { UseShellExecute = false })?.Dispose();
        ExitRequested?.Invoke();
        return Task.CompletedTask;
    });
    private RelayCommand? _importSettings;

    public event Action? ExitRequested;

    public ObservableCollection<KnownDeviceViewModel> KnownDevices => _knownDevices ??= new(SeedKnownDevices()
        .OrderByDescending(d => d.LastConnected).Select(d => new KnownDeviceViewModel(d, this)));

    private static List<KnownDevice> SeedKnownDevices()
    {
        if (Settings.KnownDevices.Count == 0 && Settings.LastDeviceId is { } id)
            Settings.KnownDevices.Add(new KnownDevice { Id = id, Name = Settings.LastDeviceName ?? "Headphones" });
        return Settings.KnownDevices;
    }
    private ObservableCollection<KnownDeviceViewModel>? _knownDevices;
    public bool HasKnownDevices => KnownDevices.Count > 0;

    private KnownDevice NoteKnownDevice(PairedDevice device)
    {
        var known = Settings.KnownDevices.Find(d => d.Id == device.Id);
        if (known == null)
        {
            Settings.KnownDevices.Add(known = new KnownDevice { Id = device.Id });
            KnownDevices.Add(new KnownDeviceViewModel(known, this));
            OnPropertyChanged(nameof(HasKnownDevices));
        }
        known.Name = device.Name;
        if (ModelName.Length > 0) known.Model = ModelName;
        known.LastConnected = DateTime.Now;
        KnownDevices.FirstOrDefault(v => v.Device == known)?.Refresh();
        return known;
    }

    public RelayCommand ForgetDeviceCommand => _forgetDevice ??= new RelayCommand(p =>
    {
        var row = (KnownDeviceViewModel)p!;
        Settings.KnownDevices.Remove(row.Device);
        if (Settings.LastDeviceId == row.Device.Id) { Settings.LastDeviceId = null; Settings.LastDeviceName = null; }
        Settings.Save();
        KnownDevices.Remove(row);
        if (_watchedDevices.Remove(row.Device.Id, out var watched)) watched.Dispose();
        OnPropertyChanged(nameof(HasKnownDevices));
        OnPropertyChanged(nameof(AutoConnectTargetName));
        return Task.CompletedTask;
    });
    private RelayCommand? _forgetDevice;

    public RelayCommand ConnectKnownDeviceCommand => _connectKnown ??= new RelayCommand(async p =>
    {
        var row = (KnownDeviceViewModel)p!;
        if (Devices.All(d => d.Id != row.Device.Id)) await RefreshDevicesAsync();
        SelectedDevice = Devices.FirstOrDefault(d => d.Id == row.Device.Id)
                         ?? throw new InvalidOperationException($"{row.Device.Name} is no longer paired with this PC.");
        if (IsConnected) await DisconnectAsync();
        await ConnectAsync();
    }, _ => !IsBusy);
    private RelayCommand? _connectKnown;

    public bool BluetoothLeFallback { get => Settings.BluetoothLeFallback; set { Settings.BluetoothLeFallback = value; Settings.Save(); OnPropertyChanged(); } }
    public bool AutoReconnect { get => Settings.AutoReconnect; set { Settings.AutoReconnect = value; Settings.Save(); OnPropertyChanged(); } }
    public bool SetDefaultAudioOnConnect { get => Settings.SetDefaultAudioOnConnect; set { Settings.SetDefaultAudioOnConnect = value; Settings.Save(); OnPropertyChanged(); } }
    public bool FirmwareAutoCheck { get => Settings.FirmwareAutoCheck; set { Settings.FirmwareAutoCheck = value; Settings.Save(); OnPropertyChanged(); } }

    private CancellationTokenSource? _reconnectCts;
    private readonly HashSet<string> _bluetoothDropped = new();
    private bool _reconnecting;

    private KnownDevice? _connectedDevice;
    private IReadOnlyList<NoiseOnConnectOption> _noiseOnConnectOptions = [];

    public IReadOnlyList<NoiseOnConnectOption> NoiseOnConnectOptions => _noiseOnConnectOptions;

    public NoiseOnConnectOption? NoiseOnConnectChoice
    {
        get => _noiseOnConnectOptions.FirstOrDefault(o => o.Mode == _connectedDevice?.NoiseOnConnect);
        set
        {
            if (value == null || _connectedDevice is not { } known || known.NoiseOnConnect == value.Mode) return;
            known.NoiseOnConnect = value.Mode;
            Settings.Save();
            OnPropertyChanged();
        }
    }

    private void LoadNoiseOnConnect(KnownDevice known)
    {
        var options = new List<NoiseOnConnectOption> { new(NoiseOnConnect.DontChange, "Don't change") };
        if (HasNcOption) options.Add(new(NoiseOnConnect.NoiseCancelling, "Noise cancelling"));
        if (HasWindOption) options.Add(new(NoiseOnConnect.WindReduction, "Wind noise reduction"));
        if (HasAmbientOption) options.Add(new(NoiseOnConnect.Ambient, "Ambient sound"));
        if (HasNcSs) options.Add(new(NoiseOnConnect.NcStable, "NC (stable sound)"));
        options.Add(new(NoiseOnConnect.Off, "Off"));
        _connectedDevice = known;
        _noiseOnConnectOptions = options;
        OnPropertyChanged(nameof(NoiseOnConnectOptions));
        OnPropertyChanged(nameof(NoiseOnConnectChoice));
    }

    private void ApplyNoiseOnConnect(KnownDevice known)
    {
        if (_headset is not { } h || !HasNcAsm || _noiseOnConnectOptions.All(o => o.Mode != known.NoiseOnConnect)) return;
        var target = known.NoiseOnConnect switch
        {
            NoiseOnConnect.NoiseCancelling => WithNc(wind: false),
            NoiseOnConnect.WindReduction => WithNc(wind: true),
            NoiseOnConnect.Ambient => _nc with { Mode = NcAsmModeKind.Ambient },
            NoiseOnConnect.NcStable => _nc with { Mode = NcAsmModeKind.NcSs },
            NoiseOnConnect.Off => _nc with { Mode = NcAsmModeKind.Off },
            _ => _nc,
        };
        if (target == _nc) return;
        _nc = target;
        RaiseNc();
        OnDesktopStateChanged();
        AddLog("ℹ", $"Noise control on connect: {NoiseControlText}");
        _ = App.Run(() => h.SetNcAsmAsync(target));
    }

    private void OnConnectedExtras(PairedDevice device, KnownDevice known)
    {
        _reconnectCts?.Cancel();
        History.Today.Sessions++;
        _handsFreeWarned = false;
        if (known.ProfileOnConnect.Length > 0 && Profiles.FirstOrDefault(p => p.Name == known.ProfileOnConnect) is { } profile)
            _ = App.Run(() => ApplyProfileAsync(profile));
        RunConnectRules();
        bool stayedOn = !_bluetoothDropped.Remove(known.Id) && _reconnecting;
        LoadNoiseOnConnect(known);
        if (!stayedOn) ApplyNoiseOnConnect(known);
        if (Settings.SetDefaultAudioOnConnect) UseAsDefaultAudio(device.Name);
        if (Settings.FirmwareAutoCheck) _ = App.Run(() => FirmwareAutoCheckAsync(known));
        RaiseActivity();
    }

    private void UseAsDefaultAudio(string bluetoothName) => _ = Task.Run(async () =>
    {
        try
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (AudioEndpoints.FindStereo(bluetoothName) is { } endpoint)
                {
                    if (!endpoint.IsDefault)
                    {
                        AudioEndpoints.SetDefault(endpoint.Id);
                        AddLog("ℹ", $"Made \"{endpoint.Name}\" the default Windows playback device");
                    }
                    return;
                }
                await Task.Delay(2000);
            }
            AddLog("ℹ", $"No Windows playback device named after {bluetoothName} was found");
        }
        catch (Exception ex) { AddLog("ℹ", $"Could not change the default playback device: {ex.Message}"); }
    });

    private async Task FirmwareAutoCheckAsync(KnownDevice known)
    {
        if (DateTime.Now - known.LastFirmwareCheck < TimeSpan.FromHours(24)) return;
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (_headset is not { } h || h.Actions.Find(a => a.Key == "fw:check") is not { } check) return;
        await h.RunActionAsync(check);
        known.LastFirmwareCheck = DateTime.Now;
        Settings.Save();
        if (h.Infos.Find(i => i.Key == "fw:status")?.Text is { } text && text.Contains("is available", StringComparison.OrdinalIgnoreCase))
            Notification?.Invoke($"{ModelName}: firmware update", $"{text}. See Sound & settings › Firmware update.", false);
    }

    private async Task ReconnectAfterLossAsync(PairedDevice device)
    {
        _reconnectCts?.Cancel();
        var cts = _reconnectCts = new CancellationTokenSource();
        bool explained = false;
        foreach (int seconds in new[] { 5, 15, 30, 60, 120 })
        {
            try { await Task.Delay(TimeSpan.FromSeconds(seconds), cts.Token); } catch (OperationCanceledException) { return; }
            if (IsConnected) return;
            if (IsBusy) continue;
            await RefreshDevicesAsync();
            if (cts.IsCancellationRequested || IsConnected) return;
            if (Devices.FirstOrDefault(d => d.Id == device.Id) is not { IsConnected: true } current)
            {
                _bluetoothDropped.Add(device.Id);
                continue;
            }
            if (!explained)
            {
                explained = true;
                Notification?.Invoke("Control connection closed", $"{device.Name} is still connected for audio, but its control channel closed. " +
                    "Another controller, such as the Sony app on a phone, may have taken over. SC Flow is retrying.", true);
            }
            SelectedDevice = current;
            AddLog("ℹ", $"Reconnecting to {current.Name}…");
            _reconnecting = true;
            try
            {
                await ConnectAsync();
                Notification?.Invoke("SC Flow", $"Reconnected to {ModelName}", false);
                return;
            }
            catch (Exception ex) { AddLog("ℹ", $"Reconnect failed: {ex.Message}"); }
            finally { _reconnecting = false; }
        }
    }
}

public sealed record NoiseOnConnectOption(NoiseOnConnect Mode, string Name);

public sealed class KnownDeviceViewModel(KnownDevice device, MainViewModel owner) : Observable
{
    public KnownDevice Device { get; } = device;
    public string Name => Device.Model.Length > 0 && !Device.Model.Equals(Device.Name, StringComparison.OrdinalIgnoreCase)
        ? $"{Device.Name} ({Device.Model})" : Device.Name;
    public string Detail => Device.LastConnected == default ? "" : $"Last connected {Device.LastConnected:d MMM yyyy, HH:mm}";
    public string ProfileOnConnect
    {
        get => Device.ProfileOnConnect;
        set { Device.ProfileOnConnect = value ?? ""; AppSettings.Current.Save(); OnPropertyChanged(); }
    }
    public MainViewModel Owner => owner;
    public void Refresh() { OnPropertyChanged(nameof(Name)); OnPropertyChanged(nameof(Detail)); }
}
