using System.IO;
using System.Windows.Media;
using SCFlow.App.Services;
using SCFlow.Protocol.Device;

namespace SCFlow.App.ViewModels;

public enum DeviceKind { Headband, Earbuds }

public enum NoiseVisual { None, Off, NoiseCancelling, Ambient }

public sealed record BatteryItem(string Label, int Percent, bool Charging)
{
    public string PercentText => $"{Percent}%";
    public bool IsLow => Percent <= 20 && !Charging;
}

public sealed record BodyColorChoice(string Name, Color Color)
{
    public SolidColorBrush Brush { get; } = new(Color);
}

public sealed partial class MainViewModel
{
    private static readonly Dictionary<byte, BodyColorChoice> SonyColors = new()
    {
        [1] = new("Black", Color.FromRgb(0x24, 0x25, 0x28)),
        [2] = new("White", Color.FromRgb(0xE8, 0xE5, 0xE0)),
        [3] = new("Silver", Color.FromRgb(0xC6, 0xC6, 0xC4)),
        [4] = new("Red", Color.FromRgb(0xA3, 0x2A, 0x2E)),
        [5] = new("Blue", Color.FromRgb(0x2F, 0x46, 0x6E)),
        [6] = new("Pink", Color.FromRgb(0xE2, 0xB4, 0xB8)),
        [7] = new("Yellow", Color.FromRgb(0xE3, 0xC4, 0x6C)),
        [8] = new("Green", Color.FromRgb(0x6C, 0x87, 0x6B)),
        [9] = new("Gray", Color.FromRgb(0x6A, 0x6D, 0x71)),
        [10] = new("Gold", Color.FromRgb(0xB4, 0x98, 0x66)),
        [11] = new("Cream", Color.FromRgb(0xEA, 0xE0, 0xCC)),
        [12] = new("Orange", Color.FromRgb(0xD3, 0x76, 0x45)),
        [13] = new("Brown", Color.FromRgb(0x6B, 0x4E, 0x3B)),
        [14] = new("Violet", Color.FromRgb(0x77, 0x69, 0xA3)),
    };

    private static readonly Color DefaultBody = Color.FromRgb(0x2E, 0x2F, 0x33);

    private string DeviceKey => IsConnected && ModelName.Length > 0 ? ModelName : SelectedDevice?.Name ?? "";

    public string HeaderTitle => IsConnected && ModelName.Length > 0 ? ModelName : SelectedDevice?.Name ?? "No headphones";

    public string HeaderSubtitle => IsConnected
        ? (Firmware.Length > 0 ? $"Firmware {Firmware}" : "Connected")
        : SelectedDevice == null ? "Pair your headphones in Windows first" : SelectedDevice.IsConnected ? "Ready to connect" : "Not connected";

    public DeviceKind DeviceKind
    {
        get
        {
            if (IsConnected && _headset?.Battery is { } b && (b.Left != null || b.Right != null)) return DeviceKind.Earbuds;
            var n = DeviceKey;
            return n.StartsWith("WF-", StringComparison.OrdinalIgnoreCase)
                || n.Contains("LinkBuds", StringComparison.OrdinalIgnoreCase)
                || n.Contains("Buds", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("WI-", StringComparison.OrdinalIgnoreCase)
                ? DeviceKind.Earbuds : DeviceKind.Headband;
        }
    }

    public Color DeviceColor
    {
        get
        {
            if (IsConnected && _headset?.Info?.Color is { } code && SonyColors.TryGetValue(code, out var reported))
                return reported.Color;
            return DefaultBody;
        }
    }

    private string? _sonyImagePath, _sonyAnimePath;
    private string? _sonyAssetsKey;

    public string? SonyAnimePath => _sonyAnimePath;

    public string? SonyImagePath => _sonyImagePath;

    private SonyAssets? _sonyAssets;

    public Brush? SonyHeaderBrush
    {
        get
        {
            if (_sonyAssets is not { HeaderColor1: int c1, HeaderColor2: int c2 }) return null;
            var brush = new LinearGradientBrush(ToColor(c1), ToColor(c2), new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
            brush.Freeze();
            return brush;
        }
    }

    public bool? SonyHeaderIsDark => SonyHeaderBrush != null ? _sonyAssets?.HeaderIsDark : null;

    public Color? SonySourceColor => _sonyAssets?.SourceColor is int c ? ToColor(c) : null;

    private static Color ToColor(int argb) =>
        Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    public bool HasSonyAnime => SonyAnimePath != null;
    public bool HasSonyStill => SonyAnimePath == null && SonyImagePath != null;
    public bool ShowIllustration => SonyAnimePath == null && SonyImagePath == null;

    private async Task FetchSonyAssetsAsync()
    {
        var key = DeviceKey;
        if (key.Length == 0) return;
        if (key == _sonyAssetsKey && (_sonyAnimePath != null || _sonyImagePath != null)) return;

        string model = IsConnected && ModelName.Length > 0 ? ModelName : key;
        byte color = IsConnected ? _headset?.Info?.Color ?? 0 : (byte)0;
        try
        {
            var assets = await SonyModelAssets.GetAsync(model, color);
            if (DeviceKey != key) return;
            _sonyAssetsKey = key;
            _sonyAssets = assets;
            _sonyAnimePath = assets?.AnimePath;
            _sonyImagePath = assets?.ImagePath;
            _ui.Invoke(RaiseHeader);
        }
        catch { }
    }

    public NoiseVisual NoiseVisual => !IsConnected || !HasNcAsm ? NoiseVisual.None : _nc.Mode switch
    {
        NcAsmModeKind.NoiseCancelling or NcAsmModeKind.NcSs => NoiseVisual.NoiseCancelling,
        NcAsmModeKind.Ambient => NoiseVisual.Ambient,
        _ => NoiseVisual.Off,
    };

    public IReadOnlyList<BatteryItem> BatteryItems
    {
        get
        {
            if (!IsConnected || _headset?.Battery is not { } b) return [];
            var list = new List<BatteryItem>();
            if (b.Single is { } s) list.Add(new BatteryItem("", s.Percent, s.Charging));
            if (b.Left is { } l) list.Add(new BatteryItem("L", l.Percent, l.Charging));
            if (b.Right is { } r) list.Add(new BatteryItem("R", r.Percent, r.Charging));
            if (b.Case is { } c) list.Add(new BatteryItem("Case", c.Percent, c.Charging));
            return list;
        }
    }

    private void RaiseHeader()
    {
        foreach (var n in new[] { nameof(HeaderTitle), nameof(HeaderSubtitle), nameof(DeviceKind), nameof(DeviceColor),
                     nameof(NoiseVisual), nameof(BatteryItems),
                     nameof(SonyAnimePath), nameof(SonyImagePath), nameof(HasSonyAnime), nameof(HasSonyStill), nameof(ShowIllustration),
                     nameof(SonyHeaderBrush), nameof(SonyHeaderIsDark), nameof(SonySourceColor) })
            OnPropertyChanged(n);
    }
}
