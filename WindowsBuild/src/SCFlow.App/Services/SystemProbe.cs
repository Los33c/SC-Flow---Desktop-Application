using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Networking.Connectivity;

namespace SCFlow.App.Services;

public static class SystemProbe
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    public static string? ForegroundProcess()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return null;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return null;
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch { return null; }
    }

    public static string NormalizeProcess(string name)
    {
        name = name.Trim().Trim('"');
        int slash = name.LastIndexOfAny(['\\', '/']);
        if (slash >= 0) name = name[(slash + 1)..];
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    public static bool IsProcessRunning(string name)
    {
        try
        {
            var found = Process.GetProcessesByName(NormalizeProcess(name));
            foreach (var p in found) p.Dispose();
            return found.Length > 0;
        }
        catch { return false; }
    }

    private const string MicKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";

    public static bool MicrophoneInUse()
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(MicKey);
            if (root == null) return false;
            if (AnyActive(root)) return true;
            using var nonPackaged = root.OpenSubKey("NonPackaged");
            return nonPackaged != null && AnyActive(nonPackaged);
        }
        catch { return false; }

        static bool AnyActive(RegistryKey parent)
        {
            foreach (var name in parent.GetSubKeyNames())
            {
                using var app = parent.OpenSubKey(name);
                if (app?.GetValue("LastUsedTimeStop") is long stop && stop == 0 &&
                    app.GetValue("LastUsedTimeStart") is long start && start != 0) return true;
            }
            return false;
        }
    }

    private static string? _ssid;
    private static DateTime _ssidRead;

    public static string? WifiName()
    {
        if (DateTime.UtcNow - _ssidRead < TimeSpan.FromSeconds(20)) return _ssid;
        _ssidRead = DateTime.UtcNow;
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            _ssid = profile is { IsWlanConnectionProfile: true } ? profile.WlanConnectionProfileDetails?.GetConnectedSsid() : null;
            if (string.IsNullOrEmpty(_ssid)) _ssid = null;
        }
        catch { _ssid = null; }
        return _ssid;
    }

    public static (TimeSpan From, TimeSpan To)? ParseTimeRange(string text)
    {
        var parts = text.Split(['-', '–'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || ParseTime(parts[0]) is not { } from || ParseTime(parts[1]) is not { } to) return null;
        return (from, to);

        static TimeSpan? ParseTime(string s)
        {
            if (int.TryParse(s, out int h) && h is >= 0 and <= 24) return TimeSpan.FromHours(h % 24);
            return TimeSpan.TryParseExact(s, [@"h\:mm", @"hh\:mm"], null, out var t) ? t : null;
        }
    }

    public static bool InTimeRange(string text, DateTime now)
    {
        if (ParseTimeRange(text) is not { } r) return false;
        var t = now.TimeOfDay;
        return r.From <= r.To ? t >= r.From && t < r.To : t >= r.From || t < r.To;
    }
}
