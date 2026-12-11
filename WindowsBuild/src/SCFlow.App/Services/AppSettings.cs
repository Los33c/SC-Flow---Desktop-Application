using System.IO;
using System.Text.Json;
using SCFlow.Protocol.Device;

namespace SCFlow.App.Services;

public sealed class Profile
{
    public string Name { get; set; } = "";
    public string Model { get; set; } = "";
    public NcAsmState? Nc { get; set; }
    public byte? EqPreset { get; set; }
    public int[]? EqBands { get; set; }
    public int? ClearBass { get; set; }
    public Dictionary<string, bool> Toggles { get; set; } = new();
    public Dictionary<string, byte> Choices { get; set; } = new();
    public Dictionary<string, int> Sliders { get; set; } = new();

    public static readonly HashSet<string> Categories = new(StringComparer.OrdinalIgnoreCase)
    {
        "Sound", "Sound effects", "Equalizer", "Noise control", "Noise cancelling", "Speak-to-Chat",
        "Adaptive Sound Control", "Controls", "Playback", "Voice guidance", "Optimization", "Safe listening",
    };
}

public sealed class EqCurve
{
    public string Name { get; set; } = "";
    public int[] Bands { get; set; } = [];
    public int? ClearBass { get; set; }
    public override string ToString() => Name;
}

public enum NoiseOnConnect
{
    DontChange = 0,
    NoiseCancelling = 1,
    WindReduction = 2,
    Ambient = 3,
    Off = 4,
    NcStable = 5,
}

public sealed class KnownDevice
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Model { get; set; } = "";
    public DateTime LastConnected { get; set; }
    public string ProfileOnConnect { get; set; } = "";
    public NoiseOnConnect NoiseOnConnect { get; set; }
    public DateTime LastFirmwareCheck { get; set; }
}

public enum RuleTrigger
{
    AppInFront = 0,
    AppRunning = 1,
    MicInUse = 2,
    TimeOfDay = 3,
    WifiNetwork = 4,
    HeadphonesConnect = 5,
}

public sealed class AutomationRule
{
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public RuleTrigger Trigger { get; set; }
    public string Parameter { get; set; } = "";
    public string ProfileName { get; set; } = "";
    public DesktopActionKind Action { get; set; }
    public string Target { get; set; } = "";
}

public sealed class AppSettings
{
    public string? LastDeviceId { get; set; }
    public string? LastDeviceName { get; set; }
    public bool AutoConnect { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool LowBatteryAlerts { get; set; } = true;
    public int LowBatteryThreshold { get; set; } = 20;
    public bool HotkeysEnabled { get; set; } = true;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }
    public List<Profile> Profiles { get; set; } = new();
    public List<QuickAccessShortcut> QuickAccessShortcuts { get; set; } = new();

    public bool ShowOverlay { get; set; } = true;
    public Dictionary<string, string>? Hotkeys { get; set; }

    public bool AutomationEnabled { get; set; } = true;
    public List<AutomationRule> Rules { get; set; } = new();
    public string FallbackProfile { get; set; } = "";

    public bool RefreshReminder { get; set; }
    public int RefreshFrequency { get; set; } = 1;
    public int RefreshContent { get; set; } = 1;

    public List<EqCurve> EqCurves { get; set; } = new();
    public List<KnownDevice> KnownDevices { get; set; } = new();
    public bool AutoReconnect { get; set; } = true;
    public bool BluetoothLeFallback { get; set; }
    public bool SetDefaultAudioOnConnect { get; set; }
    public bool WarnHandsFree { get; set; } = true;
    public bool FirmwareAutoCheck { get; set; }
    public double? MiniLeft { get; set; }
    public double? MiniTop { get; set; }

    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCFlow");
    public static readonly string FilePath = Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Current { get; } = Load();

    private static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
        }
        catch { }
        return new AppSettings();
    }

    public static bool SuppressSave { get; set; }

    public void Save()
    {
        if (SuppressSave) return;
        try
        {
            Directory.CreateDirectory(Folder);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch { }
    }
}
