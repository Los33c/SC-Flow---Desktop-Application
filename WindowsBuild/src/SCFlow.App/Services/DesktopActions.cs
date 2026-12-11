using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace SCFlow.App.Services;

public enum DesktopActionKind
{
    None = 0,
    Open = 1,
    PlayPause = 2,
    NextTrack = 3,
    PreviousTrack = 4,
    MuteVolume = 5,
    CycleNoiseControl = 6,
    ShowSCFlow = 7,
}

public sealed record DesktopActionOption(DesktopActionKind Kind, string Name);

public sealed class QuickAccessShortcut
{
    public string Gesture { get; set; } = "";
    public DesktopActionKind Kind { get; set; }
    public string Target { get; set; } = "";
    public string Arguments { get; set; } = "";
}

public static class DesktopActions
{
    public static IReadOnlyList<DesktopActionOption> Options { get; } =
    [
        new(DesktopActionKind.None, "Nothing"),
        new(DesktopActionKind.Open, "Open an app, file or website"),
        new(DesktopActionKind.PlayPause, "Play / pause media"),
        new(DesktopActionKind.NextTrack, "Next track"),
        new(DesktopActionKind.PreviousTrack, "Previous track"),
        new(DesktopActionKind.MuteVolume, "Mute / unmute the PC"),
        new(DesktopActionKind.CycleNoiseControl, "Cycle noise control"),
        new(DesktopActionKind.ShowSCFlow, "Show SC Flow"),
    ];

    public static void Open(string target, string arguments)
    {
        target = Environment.ExpandEnvironmentVariables(target.Trim().Trim('"'));
        if (target.Length == 0) throw new InvalidOperationException("Choose what to open first.");
        var psi = new ProcessStartInfo(target) { UseShellExecute = true };
        if (!string.IsNullOrWhiteSpace(arguments)) psi.Arguments = arguments.Trim();
        if (File.Exists(target)) psi.WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(target)) ?? "";
        Process.Start(psi)?.Dispose();
    }

    private const byte VkVolumeMute = 0xAD, VkMediaNext = 0xB0, VkMediaPrev = 0xB1, VkMediaPlayPause = 0xB3;
    private const uint KeyeventfExtendedKey = 0x1, KeyeventfKeyUp = 0x2;

    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extraInfo);

    public static void PressKey(DesktopActionKind kind)
    {
        byte vk = kind switch
        {
            DesktopActionKind.PlayPause => VkMediaPlayPause,
            DesktopActionKind.NextTrack => VkMediaNext,
            DesktopActionKind.PreviousTrack => VkMediaPrev,
            DesktopActionKind.MuteVolume => VkVolumeMute,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        keybd_event(vk, 0, KeyeventfExtendedKey, UIntPtr.Zero);
        keybd_event(vk, 0, KeyeventfExtendedKey | KeyeventfKeyUp, UIntPtr.Zero);
    }
}
