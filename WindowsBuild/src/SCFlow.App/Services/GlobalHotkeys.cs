using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace SCFlow.App.Services;

public sealed record HotkeyAction(string Id, string Title, string DefaultKeys);

public sealed class GlobalHotkeys : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModWin = 0x8, ModNoRepeat = 0x4000;

    public static IReadOnlyList<HotkeyAction> Actions { get; } = BuildActions();

    private static List<HotkeyAction> BuildActions()
    {
        var list = new List<HotkeyAction>
        {
            new("nc:cycle", "Cycle noise control", "Ctrl+Alt+N"),
            new("nc:on", "Noise cancelling", ""),
            new("nc:ambient", "Ambient sound", ""),
            new("nc:off", "Noise control off", ""),
            new("volume:up", "Headphone volume up", ""),
            new("volume:down", "Headphone volume down", ""),
            new("media:playpause", "Play / pause", ""),
            new("mini", "Show or hide the mini panel", "Ctrl+Alt+M"),
            new("show", "Show SC Flow", ""),
            new("break", "Start a breathing break", ""),
        };
        for (int i = 1; i <= 9; i++) list.Add(new($"profile:{i}", $"Apply profile {i}", $"Ctrl+Alt+{i}"));
        return list;
    }

    public static string KeysFor(HotkeyAction a) =>
        AppSettings.Current.Hotkeys is { } map && map.TryGetValue(a.Id, out var keys) ? keys : a.DefaultKeys;

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly HwndSource _source;
    private readonly Dictionary<int, string> _ids = new();

    public event Action<string>? Triggered;

    public List<string> Conflicts { get; } = new();

    public GlobalHotkeys(Window window)
    {
        var helper = new WindowInteropHelper(window);
        _source = HwndSource.FromHwnd(helper.EnsureHandle());
        _source.AddHook(WndProc);
    }

    public void Enable(bool on)
    {
        foreach (var id in _ids.Keys) UnregisterHotKey(_source.Handle, id);
        _ids.Clear();
        Conflicts.Clear();
        if (!on) return;
        int next = 1;
        foreach (var action in Actions)
        {
            string keys = KeysFor(action);
            if (keys.Length == 0) continue;
            if (Parse(keys) is { } k && RegisterHotKey(_source.Handle, next, k.Mods | ModNoRepeat, k.Vk)) _ids[next++] = action.Id;
            else Conflicts.Add(keys);
        }
    }

    public static (uint Mods, uint Vk)? Parse(string keys)
    {
        uint mods = 0;
        Key key = Key.None;
        foreach (var part in keys.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": mods |= ModControl; break;
                case "alt": mods |= ModAlt; break;
                case "shift": mods |= ModShift; break;
                case "win": mods |= ModWin; break;
                default:
                    string name = part.Length == 1 && char.IsDigit(part[0]) ? "D" + part : part;
                    if (!Enum.TryParse(name, ignoreCase: true, out key)) return null;
                    break;
            }
        }
        if (mods == 0 || key == Key.None) return null;
        return (mods, (uint)KeyInterop.VirtualKeyFromKey(key));
    }

    public static string? Describe(Key key, ModifierKeys modifiers)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.System or Key.None) return null;
        if (modifiers == ModifierKeys.None) return null;
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        string name = key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString();
        parts.Add(name);
        return string.Join("+", parts);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmHotkey) return IntPtr.Zero;
        if (_ids.TryGetValue(wParam.ToInt32(), out var action)) Triggered?.Invoke(action);
        handled = true;
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Enable(false);
        _source.RemoveHook(WndProc);
    }
}
