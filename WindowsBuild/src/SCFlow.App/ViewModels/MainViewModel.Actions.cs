using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using SCFlow.App.Services;
using SCFlow.Protocol.Device;

namespace SCFlow.App.ViewModels;

public sealed partial class MainViewModel
{
    public event Action<string, string>? Overlay;
    public event Action? MiniPanelRequested;
    public event Action<int, int>? BreathingRequested;

    internal void Announce(string title, string text)
    {
        if (Settings.ShowOverlay) Overlay?.Invoke(title, text);
        else Notification?.Invoke(title, text, false);
    }

    public bool ShowOverlay { get => Settings.ShowOverlay; set { Settings.ShowOverlay = value; Settings.Save(); OnPropertyChanged(); } }

    public void RunAction(string id)
    {
        switch (id)
        {
            case "nc:cycle": CycleNoiseControl(); break;
            case "nc:on": SetAndAnnounceNc(NcAsmModeKind.NoiseCancelling); break;
            case "nc:ambient": SetAndAnnounceNc(NcAsmModeKind.Ambient); break;
            case "nc:off": SetAndAnnounceNc(NcAsmModeKind.Off); break;
            case "volume:up": StepVolume(+1); break;
            case "volume:down": StepVolume(-1); break;
            case "media:playpause": DesktopActions.PressKey(DesktopActionKind.PlayPause); break;
            case "mini": MiniPanelRequested?.Invoke(); break;
            case "show": ShowWindowRequested?.Invoke(); break;
            case "break": StartBreak(); break;
            default:
                if (id.StartsWith("profile:", StringComparison.Ordinal) && int.TryParse(id[8..], out int n)) ApplyProfileByNumber(n);
                break;
        }
    }

    private void SetAndAnnounceNc(NcAsmModeKind mode, bool wind = false)
    {
        if (!IsConnected || !HasNcAsm) return;
        SetNoiseControl(mode, wind);
        Announce(ModelName, NoiseControlText);
    }

    private void StepVolume(int delta)
    {
        if (!IsConnected || !HasVolume) return;
        Volume = Math.Clamp(Volume + delta, 0, VolumeMax);
        Announce("Headphone volume", $"{Volume} / {VolumeMax}");
    }

    public ObservableCollection<HotkeyRowViewModel> HotkeyRows => _hotkeyRows ??= new(GlobalHotkeys.Actions.Select(a => new HotkeyRowViewModel(a, this)));
    private ObservableCollection<HotkeyRowViewModel>? _hotkeyRows;

    internal void SetHotkey(HotkeyRowViewModel row, string keys)
    {
        var map = Settings.Hotkeys ??= GlobalHotkeys.Actions.ToDictionary(a => a.Id, a => a.DefaultKeys);
        if (keys.Length > 0)
            foreach (var other in HotkeyRows.Where(r => r != row && string.Equals(r.Keys, keys, StringComparison.OrdinalIgnoreCase)))
            {
                map[other.Action.Id] = "";
                other.Refresh();
            }
        map[row.Action.Id] = keys;
        Settings.Save();
        row.Refresh();
        HotkeysToggled?.Invoke(Settings.HotkeysEnabled);
    }

    public RelayCommand ResetHotkeysCommand => _resetHotkeys ??= new RelayCommand(() =>
    {
        Settings.Hotkeys = null;
        Settings.Save();
        foreach (var r in HotkeyRows) r.Refresh();
        HotkeysToggled?.Invoke(Settings.HotkeysEnabled);
        return Task.CompletedTask;
    });
    private RelayCommand? _resetHotkeys;

    public async Task<string> ExecuteCommandAsync(string[] args) =>
        await await _ui.InvokeAsync(() => CommandAsync(args));

    private async Task<string> CommandAsync(string[] args)
    {
        if (args.Length == 0) return CommandPipe.Help;
        string verb = args[0].TrimStart('-', '/').ToLowerInvariant();
        string arg = args.Length > 1 ? string.Join(' ', args.Skip(1).Where(a => a != "--json")) : "";
        bool json = args.Contains("--json");

        switch (verb)
        {
            case "help" or "h" or "?": return CommandPipe.Help;
            case "status": return json ? StatusJson() : StatusText();
            case "log":
                int take = int.TryParse(arg, out int n) && n > 0 ? n : 40;
                return string.Join("\n", Log.Skip(Math.Max(0, Log.Count - take)).Select(l => $"{l.TimeText} {l.Direction} {l.Text}"));
            case "show": ShowWindowRequested?.Invoke(); return "ok";
            case "mini": MiniPanelRequested?.Invoke(); return "ok";
            case "break": StartBreak(); return "ok";
            case "widget": return await WidgetCommandAsync(args[1..]);
            case "connect":
                if (IsConnected) return $"already connected to {ModelName}";
                await ConnectToLastAsync();
                return $"connected to {ModelName}";
        }

        if (!IsConnected || _headset is not { } h) return "error: not connected to any headphones";
        switch (verb)
        {
            case "functions":
                return string.Join("\n", h.SupportedFunctions.Select(f => $"T{f.Table} 0x{f.Function:X2} {f.Name}"));
            case "info":
                return string.Join("\n", h.Infos.ToArray().Where(i => arg.Length == 0 || i.Key.StartsWith(arg, StringComparison.OrdinalIgnoreCase))
                    .Select(i => $"{i.Key} | {i.Title} | {i.Text}"));
            case "firmware":
                if (h.Actions.Find(x => x.Key == "fw:check") is not { } check) return "error: these headphones don't report firmware update support";
                if (arg.Equals("dryrun", StringComparison.OrdinalIgnoreCase))
                    return h is Protocol.Device.V2.V2Headset v2 ? await v2.FirmwareDryRunAsync() : "error: not available for this headset";
                if (arg.Equals("target", StringComparison.OrdinalIgnoreCase))
                    return FirmwareTargetRows.Count > 0 ? string.Join("\n", FirmwareTargetRows.Select(r => $"{r.Label}: {r.Value}")) : FirmwareTargetNote;
                if (arg.Equals("probe", StringComparison.OrdinalIgnoreCase))
                {
                    if (h.Actions.Find(x => x.Key == "fw:probe") is not { } probe) return "error: these headphones have no separate update channel to check";
                    await h.RunActionAsync(probe);
                    return h.Infos.Find(i => i.Key == "fw:channel")?.Text ?? "";
                }
                await h.RunActionAsync(check);
                return string.Join("\n", h.Infos.ToArray().Where(i => i.Key.StartsWith("fw:", StringComparison.Ordinal)).Select(i => $"{i.Title}: {i.Text}"));
            case "disconnect": await DisconnectAsync(); return "disconnected";
            case "poweroff": await h.PowerOffAsync(); return "powering off";
            case "nc":
                if (!HasNcAsm) return "error: these headphones have no noise control";
                switch (arg.ToLowerInvariant())
                {
                    case "on" or "nc" or "cancel" or "cancelling": SetNoiseControl(NcAsmModeKind.NoiseCancelling); break;
                    case "wind": SetNoiseControl(NcAsmModeKind.NoiseCancelling, wind: true); break;
                    case "ambient" or "amb": SetNoiseControl(NcAsmModeKind.Ambient); break;
                    case "off": SetNoiseControl(NcAsmModeKind.Off); break;
                    case "cycle" or "": CycleNoiseControl(); break;
                    default: return "error: use nc on|ambient|wind|off|cycle";
                }
                return NoiseControlText;
            case "ambient":
                if (!HasAmbientOption) return "error: these headphones have no ambient sound mode";
                if (arg.Length > 0)
                {
                    if (!int.TryParse(arg, out int level) || level < AmbientMin || level > AmbientMax)
                        return $"error: ambient level must be {AmbientMin}-{AmbientMax}";
                    AmbientLevel = level;
                }
                SetNoiseControl(NcAsmModeKind.Ambient);
                return NoiseControlText;
            case "profile":
                var profile = int.TryParse(arg, out int number) && number >= 1 && number <= Profiles.Count
                    ? Profiles[number - 1]
                    : Profiles.FirstOrDefault(p => string.Equals(p.Name, arg, StringComparison.CurrentCultureIgnoreCase));
                if (profile == null) return $"error: no profile \"{arg}\". Profiles: {string.Join(", ", Profiles.Select(p => p.Name))}";
                await ApplyProfileAsync(profile);
                return Status;
            case "eq":
                if (EqPresets.FirstOrDefault(p => string.Equals(p.Name, arg, StringComparison.CurrentCultureIgnoreCase)) is { } preset)
                {
                    await h.SetEqPresetAsync(preset.Id);
                    return $"equalizer: {preset.Name}";
                }
                if (EqCurves.FirstOrDefault(c => string.Equals(c.Name, arg, StringComparison.CurrentCultureIgnoreCase)) is { } curve)
                {
                    ApplyEqCurve(curve);
                    return $"equalizer: {curve.Name}";
                }
                return $"error: no preset or saved curve \"{arg}\". Presets: {string.Join(", ", EqPresets.Select(p => p.Name))}";
            case "volume" or "vol":
                if (!HasVolume) return "error: these headphones don't expose volume control";
                int target = arg.ToLowerInvariant() switch
                {
                    "up" or "+" => Volume + 1,
                    "down" or "-" => Volume - 1,
                    _ => int.TryParse(arg, out int v) ? v : -1,
                };
                if (target < 0 || target > VolumeMax) return $"error: volume must be 0-{VolumeMax}, up or down";
                Volume = target;
                return $"volume {Volume}/{VolumeMax}";
            case "play": await h.SendPlaybackAsync(Protocol.Device.PlaybackCommand.Play); return "ok";
            case "pause": await h.SendPlaybackAsync(Protocol.Device.PlaybackCommand.Pause); return "ok";
            case "next": await h.SendPlaybackAsync(Protocol.Device.PlaybackCommand.Next); return "ok";
            case "previous" or "prev": await h.SendPlaybackAsync(Protocol.Device.PlaybackCommand.Previous); return "ok";
            default: return $"error: unknown command \"{verb}\"\n" + CommandPipe.Help;
        }
    }

    private string StatusText()
    {
        if (!IsConnected) return "not connected";
        var sb = new StringBuilder();
        sb.AppendLine($"model: {ModelName}");
        sb.AppendLine($"firmware: {Firmware}");
        sb.AppendLine($"battery: {BatteryText.Replace("⚡", "(charging)")}");
        if (HasNcAsm) sb.AppendLine($"noise control: {NoiseControlText}");
        if (SelectedPreset is { } p) sb.AppendLine($"equalizer: {p.Name}");
        if (HasVolume) sb.AppendLine($"volume: {Volume}/{VolumeMax}");
        return sb.ToString();
    }

    private string StatusJson() => JsonSerializer.Serialize(new
    {
        connected = IsConnected,
        model = ModelName,
        firmware = Firmware,
        batteryPercent = LowestBattery,
        charging = IsCharging,
        noiseControl = IsConnected && HasNcAsm ? _nc.Mode.ToString() : null,
        ambientLevel = IsConnected && HasAmbientLevel ? _nc.AmbientLevel : (int?)null,
        equalizer = SelectedPreset?.Name,
        volume = HasVolume ? Volume : (int?)null,
        volumeMax = HasVolume ? VolumeMax : (int?)null,
    });
}

public sealed class HotkeyRowViewModel(HotkeyAction action, MainViewModel owner) : Observable
{
    public HotkeyAction Action { get; } = action;
    public string Title => Action.Title;
    public string Keys { get => GlobalHotkeys.KeysFor(Action); set => owner.SetHotkey(this, value); }
    public string Display => Keys.Length > 0 ? Keys : "Not set";
    public void Refresh() { OnPropertyChanged(nameof(Keys)); OnPropertyChanged(nameof(Display)); }
}
