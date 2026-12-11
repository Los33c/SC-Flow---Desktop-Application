using System.IO;
using SCFlow.App.Services;
using SCFlow.Protocol.Device;

namespace SCFlow.App.ViewModels;

public sealed partial class MainViewModel
{
    private string? _connectingId, _connectFailedId;

    private WidgetState WidgetSnapshot()
    {
        string? connected = IsConnected ? _connectedDevice?.Id : null;
        if (connected != null && connected == _connectFailedId) _connectFailedId = null;
        var state = new WidgetState
        {
            Devices = Settings.KnownDevices.OrderByDescending(d => d.Id == connected).ThenByDescending(d => d.LastConnected)
                .Select(d => new WidgetDevice
                {
                    Id = d.Id,
                    Name = d.Model.Length > 0 ? d.Model : d.Name,
                    Connected = d.Id == connected,
                    Connecting = d.Id == _connectingId,
                    Failed = d.Id == _connectFailedId,
                }).ToList(),
        };
        if (connected == null) return state;

        var live = state.Live = new WidgetLive
        {
            Battery = BatteryText,
            BatteryLow = LowestBattery <= 20 && !IsCharging,
            Ambient = HasNcAsm && HasAmbientOption && HasAmbientLevel ? new WidgetRange(AmbientLevel, AmbientMin, AmbientMax) : null,
            Volume = HasVolume ? new WidgetRange(Volume, 0, VolumeMax) : null,
            HasPlayback = HasPlayback,
            Playing = PlaybackStatus == "Playing",
            Track = _headset?.Playback?.Track ?? "",
            Artist = _headset?.Playback?.Artist ?? "",
            Equalizer = EqPresets.Count > 0 ? SelectedPreset?.Name ?? "" : null,
            Profiles = Profiles.Select(p => p.Name).ToList(),
        };
        if (HasNcAsm)
        {
            if (HasNcOption) live.Modes.Add(new("on", "Noise cancelling", ModeNc));
            if (HasNcSs) live.Modes.Add(new("stable", "NC (stable)", ModeNcSs));
            if (HasWindOption) live.Modes.Add(new("wind", "Wind", ModeWind));
            if (HasAmbientOption) live.Modes.Add(new("ambient", "Ambient", ModeAmbient));
            live.Modes.Add(new("off", "Off", ModeOff));
        }
        return state;
    }

    private async Task<string> WidgetCommandAsync(string[] args)
    {
        if (args.Length >= 2) await WidgetActionAsync(args[0], args[1], args.Length > 2 ? args[2] : "");
        return WidgetSnapshot().ToJson();
    }

    private async Task WidgetActionAsync(string deviceId, string verb, string value)
    {
        bool isConnected = IsConnected && _connectedDevice?.Id == deviceId;
        if (verb == "connect")
        {
            if (isConnected) return;
            if (IsBusy || _connectingId != null) throw new InvalidOperationException("SC Flow is busy. Try again in a moment.");
            var row = KnownDevices.FirstOrDefault(k => k.Device.Id == deviceId)
                ?? throw new InvalidOperationException("SC Flow no longer knows these headphones.");
            _connectingId = deviceId;
            _connectFailedId = null;
            _ = ConnectFromWidgetAsync(row);
            return;
        }
        if (!isConnected || _headset is not { } h) throw new InvalidOperationException("These headphones are not connected.");
        switch (verb)
        {
            case "disconnect": await DisconnectAsync(); break;
            case "nc":
                switch (value)
                {
                    case "on": SetNoiseControl(NcAsmModeKind.NoiseCancelling); break;
                    case "stable" when HasNcSs: SetNoiseControl(NcAsmModeKind.NcSs); break;
                    case "wind" when HasWindOption: SetNoiseControl(NcAsmModeKind.NoiseCancelling, wind: true); break;
                    case "ambient" when HasAmbientOption: SetNoiseControl(NcAsmModeKind.Ambient); break;
                    case "off": SetNoiseControl(NcAsmModeKind.Off); break;
                }
                break;
            case "ambient" when HasAmbientLevel && int.TryParse(value, out int step):
                AmbientLevel = Math.Clamp(AmbientLevel + step, AmbientMin, AmbientMax);
                break;
            case "volume" when HasVolume && int.TryParse(value, out int step):
                Volume = Math.Clamp(Volume + step, 0, VolumeMax);
                break;
            case "play": await h.SendPlaybackAsync(Protocol.Device.PlaybackCommand.Play); break;
            case "pause": await h.SendPlaybackAsync(Protocol.Device.PlaybackCommand.Pause); break;
            case "next": await h.SendPlaybackAsync(Protocol.Device.PlaybackCommand.Next); break;
            case "previous": await h.SendPlaybackAsync(Protocol.Device.PlaybackCommand.Previous); break;
            case "eq" when EqPresets.Count > 0 && int.TryParse(value, out int step):
                int at = SelectedPreset is { } p ? EqPresets.IndexOf(p) : step > 0 ? -1 : EqPresets.Count;
                await h.SetEqPresetAsync(EqPresets[(at + step + EqPresets.Count) % EqPresets.Count].Id);
                break;
            case "profile" when Profiles.FirstOrDefault(x => x.Name == value) is { } profile: await ApplyProfileAsync(profile); break;
        }
    }

    private async Task ConnectFromWidgetAsync(KnownDeviceViewModel row)
    {
        try { await ConnectKnownDeviceCommand.ExecuteAsync(row); }
        finally
        {
            _connectingId = null;
            if (!IsConnected || _connectedDevice != row.Device) _connectFailedId = row.Device.Id;
        }
    }

    private string? _widgetsText;
    private bool _widgetsAdded, _widgetsChecked;

    public bool WidgetsAdded { get { CheckWidgets(); return _widgetsAdded; } }
    public string WidgetsButtonText => WidgetsAdded ? "Repair" : "Add widgets";
    public string WidgetsText { get { CheckWidgets(); return _widgetsText ?? ""; } }

    private void CheckWidgets()
    {
        if (_widgetsChecked) return;
        _widgetsChecked = true;
        try { _widgetsAdded = WidgetPackage.IsAdded(); } catch (Exception ex) { AddLog("ℹ", $"Can't check for the widgets: {ex.Message}"); }
        _widgetsText = _widgetsAdded
            ? "Added. Press Win+W, choose +, and pin SC Flow once per headset. A widget's ⋯ menu › Customize picks its headset."
            : WidgetPackage.DeveloperMode
                ? "Adds an SC Flow widget to the Windows Widgets board (Win+W)."
                : "Needs Windows Developer Mode, because SC Flow's widget package isn't signed. Turn it on, then add the widgets.";
    }

    private void RaiseWidgets()
    {
        _widgetsChecked = false;
        foreach (var n in new[] { nameof(WidgetsAdded), nameof(WidgetsButtonText), nameof(WidgetsText) }) OnPropertyChanged(n);
    }

    public RelayCommand AddWidgetsCommand => _addWidgets ??= new RelayCommand(async () =>
    {
        if (!WidgetPackage.DeveloperMode)
        {
            DesktopActions.Open("ms-settings:developers", "");
            RaiseWidgets();
            Status = "Turn on Developer Mode in Windows Settings, then press Add widgets again.";
            return;
        }
        Status = "Adding the widgets…";
        try { await WidgetPackage.AddAsync(); }
        catch { Status = "The widgets could not be added."; throw; }
        finally { RaiseWidgets(); }
        Status = "Widgets added. Press Win+W, choose + and pin SC Flow.";
    });
    private RelayCommand? _addWidgets;

    public RelayCommand RemoveWidgetsCommand => _removeWidgets ??= new RelayCommand(async () =>
    {
        try { await WidgetPackage.RemoveAsync(); }
        finally { RaiseWidgets(); }
        Status = "Widgets removed.";
    });
    private RelayCommand? _removeWidgets;
}
