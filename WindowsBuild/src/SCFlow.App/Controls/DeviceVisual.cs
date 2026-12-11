using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SCFlow.App.ViewModels;
using Path = System.Windows.Shapes.Path;

namespace SCFlow.App.Controls;

public sealed class DeviceVisual : Grid
{
    public static readonly DependencyProperty KindProperty = Register(nameof(Kind), typeof(DeviceKind), DeviceKind.Headband);
    public static readonly DependencyProperty BodyColorProperty = Register(nameof(BodyColor), typeof(Color), Color.FromRgb(0x2B, 0x2B, 0x2E));
    public static readonly DependencyProperty PicturePathProperty = Register(nameof(PicturePath), typeof(string), null);
    public static readonly DependencyProperty AnimePathProperty = Register(nameof(AnimePath), typeof(string), null);
    public static readonly DependencyProperty StillPathProperty = Register(nameof(StillPath), typeof(string), null);
    public static readonly DependencyProperty NoiseProperty = Register(nameof(Noise), typeof(NoiseVisual), NoiseVisual.None, rebuild: false);
    public static readonly DependencyProperty IsActiveProperty = Register(nameof(IsActive), typeof(bool), false);

    public DeviceKind Kind { get => (DeviceKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Color BodyColor { get => (Color)GetValue(BodyColorProperty); set => SetValue(BodyColorProperty, value); }
    public string? PicturePath { get => (string?)GetValue(PicturePathProperty); set => SetValue(PicturePathProperty, value); }
    public string? AnimePath { get => (string?)GetValue(AnimePathProperty); set => SetValue(AnimePathProperty, value); }
    public string? StillPath { get => (string?)GetValue(StillPathProperty); set => SetValue(StillPathProperty, value); }
    public NoiseVisual Noise { get => (NoiseVisual)GetValue(NoiseProperty); set => SetValue(NoiseProperty, value); }
    public bool IsActive { get => (bool)GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }

    private static DependencyProperty Register(string name, Type type, object? def, bool rebuild = true) =>
        DependencyProperty.Register(name, type, typeof(DeviceVisual), new PropertyMetadata(def, (d, _) =>
        {
            var v = (DeviceVisual)d;
            if (rebuild) v.Rebuild(); else v.UpdateRings();
        }));

    private readonly Ellipse _glow = new() { Width = 300, Height = 300, IsHitTestVisible = false };
    private readonly Ellipse _shadow = new() { Width = 170, Height = 22, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6), IsHitTestVisible = false };
    private readonly Grid _rings = new() { IsHitTestVisible = false };
    private readonly Grid _model = new() { Margin = new Thickness(12, 4, 12, 26) };
    private readonly ScaleTransform _entry = new(1, 1);
    private readonly RotateTransform _sway = new();
    private readonly RotateTransform _tilt = new();
    private readonly TranslateTransform _float = new();
    private readonly ScaleTransform _shadowScale = new(1, 1);
    private Color _accent = Color.FromRgb(0x5F, 0xDB, 0xBA);
    private bool _loaded;

    public DeviceVisual()
    {
        ClipToBounds = false;
        Background = Brushes.Transparent;

        _shadow.RenderTransformOrigin = new Point(0.5, 0.5);
        _shadow.RenderTransform = _shadowScale;
        _shadow.Fill = new RadialGradientBrush(Color.FromArgb(0x70, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));

        _model.RenderTransformOrigin = new Point(0.5, 0.5);
        _model.RenderTransform = new TransformGroup { Children = { _entry, _sway, _tilt, _float } };
        _model.Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 10, Direction = 270, Opacity = 0.35, Color = Colors.Black };

        Children.Add(_glow);
        Children.Add(_rings);
        Children.Add(_shadow);
        Children.Add(_model);

        Loaded += (_, _) =>
        {
            _loaded = true;
            App.ThemeChanged += OnThemeChanged;
            OnThemeChanged();
            StartIdleMotion();
        };
        Unloaded += (_, _) => { _loaded = false; App.ThemeChanged -= OnThemeChanged; };
        MouseMove += OnMouseMove;
        MouseLeave += (_, _) => _tilt.BeginAnimation(RotateTransform.AngleProperty, Ease(0, 400));
    }

    public void RefreshTheme() { if (_loaded) OnThemeChanged(); }

    private void OnThemeChanged()
    {
        if (TryFindResource("Sc.AccentColor") is Color c) _accent = c;
        Rebuild();
    }

    private void Rebuild()
    {
        if (!_loaded) return;
        _model.Children.Clear();

        var custom = LoadPicture(PicturePath);
        bool isPhoto = true;
        if (custom != null)
            _model.Children.Add(new Image { Source = custom, Stretch = Stretch.Uniform, MaxHeight = 270 });
        else if (!string.IsNullOrEmpty(AnimePath) && File.Exists(AnimePath))
            _model.Children.Add(new ApngImage { SourcePath = AnimePath, Stretch = Stretch.Uniform, MaxHeight = 270, MaxDecodeSize = 440 });
        else if (!string.IsNullOrEmpty(StillPath) && File.Exists(StillPath))
            _model.Children.Add(new Image { Source = LoadPicture(StillPath), Stretch = Stretch.Uniform, MaxHeight = 270 });
        else
        {
            _model.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = Kind == DeviceKind.Earbuds ? DrawEarbuds() : DrawHeadband() });
            isPhoto = false;
        }

        var lum = Luminance(BodyColor);
        var tint = isPhoto || lum < 0.12 || lum > 0.85 ? _accent : BodyColor;
        _glow.Fill = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb(IsActive ? (byte)0x55 : (byte)0x22, tint.R, tint.G, tint.B), 0),
                new GradientStop(Color.FromArgb(IsActive ? (byte)0x18 : (byte)0x08, tint.R, tint.G, tint.B), 0.55),
                new GradientStop(Color.FromArgb(0, tint.R, tint.G, tint.B), 1),
            },
        };
        _glow.BeginAnimation(OpacityProperty, IsActive
            ? new DoubleAnimation(0.65, 1, TimeSpan.FromSeconds(3.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() }
            : null);

        _model.Opacity = IsActive ? 1 : 0.55;

        var dur = TimeSpan.FromMilliseconds(520);
        var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
        _entry.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, 1, dur) { EasingFunction = back });
        _entry.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1, dur) { EasingFunction = back });
        _model.Children[0].BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380)));

        StartIdleMotion();
        UpdateRings();
    }

    private static BitmapImage? LoadPicture(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.UriSource = new Uri(path);
            bmp.DecodePixelHeight = 600;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    private void StartIdleMotion()
    {
        double amp = IsActive ? 7 : 3;
        var floatAnim = new DoubleAnimation(-amp, amp, TimeSpan.FromSeconds(2.6))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        _float.BeginAnimation(TranslateTransform.YProperty, floatAnim);

        var shadowAnim = new DoubleAnimation(1.08, 0.86, TimeSpan.FromSeconds(2.6))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        _shadowScale.BeginAnimation(ScaleTransform.ScaleXProperty, shadowAnim);
        _shadow.BeginAnimation(OpacityProperty, new DoubleAnimation(0.9, 0.55, TimeSpan.FromSeconds(2.6))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });

        _sway.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-1.6, 1.6, TimeSpan.FromSeconds(4.1))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (ActualWidth <= 0) return;
        double x = e.GetPosition(this).X / ActualWidth - 0.5;
        _tilt.BeginAnimation(RotateTransform.AngleProperty, Ease(x * 10, 250));
    }

    private static DoubleAnimation Ease(double to, int ms) =>
        new(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };

    private void UpdateRings()
    {
        if (!_loaded) return;
        _rings.Children.Clear();
        var mode = IsActive ? Noise : NoiseVisual.None;
        if (mode is NoiseVisual.None or NoiseVisual.Off) return;

        bool inward = mode == NoiseVisual.NoiseCancelling;
        var period = TimeSpan.FromSeconds(2.7);
        for (int i = 0; i < 3; i++)
        {
            var scale = new ScaleTransform(1, 1);
            var ring = new Ellipse
            {
                Width = 250, Height = 250,
                Stroke = new SolidColorBrush(_accent),
                StrokeThickness = inward ? 2.5 : 2,
                Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale,
            };
            _rings.Children.Add(ring);

            var begin = TimeSpan.FromSeconds(period.TotalSeconds / 3 * i);
            double from = inward ? 1.3 : 0.62, to = inward ? 0.62 : 1.3;
            var s = new DoubleAnimation(from, to, period) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new QuadraticEase { EasingMode = inward ? EasingMode.EaseIn : EasingMode.EaseOut } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, s);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, s);

            var o = new DoubleAnimationUsingKeyFrames { BeginTime = begin, Duration = period, RepeatBehavior = RepeatBehavior.Forever };
            o.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
            o.KeyFrames.Add(new LinearDoubleKeyFrame(inward ? 0.0 : 0.6, KeyTime.FromPercent(0.08)));
            o.KeyFrames.Add(new LinearDoubleKeyFrame(inward ? 0.55 : 0.35, KeyTime.FromPercent(0.55)));
            o.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
            ring.BeginAnimation(OpacityProperty, o);
        }
    }

    private Canvas DrawHeadband()
    {
        var c = new Canvas { Width = 240, Height = 240 };
        var body = BodyColor;
        var dark = Shade(body, -0.38);
        var cushion = Shade(body, Luminance(body) > 0.5 ? -0.3 : -0.55);

        c.Children.Add(new Path
        {
            Data = Geometry.Parse("M 50,146 C 46,36 194,36 190,146"),
            Stroke = Gradient(body, 0.22, -0.18, vertical: true), StrokeThickness = 15,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        });
        c.Children.Add(new Path
        {
            Data = Geometry.Parse("M 62,128 C 62,62 178,62 178,128"),
            Stroke = new SolidColorBrush(cushion), StrokeThickness = 9,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        });

        foreach (var x in new[] { 43.0, 185.0 })
            Add(c, new Rectangle { Width = 12, Height = 34, RadiusX = 5, RadiusY = 5, Fill = new SolidColorBrush(dark) }, x, 132);

        foreach (var left in new[] { true, false })
        {
            double x = left ? 18 : 162;
            Add(c, new Ellipse { Width = 34, Height = 84, Fill = new SolidColorBrush(cushion) }, left ? x + 30 : x - 4, 146);
            var cup = new Ellipse { Width = 60, Height = 92, Fill = Gradient(body, 0.25, -0.22, vertical: false, flip: !left) };
            Add(c, cup, x, 140);
            Add(c, new Ellipse
            {
                Width = 44, Height = 74,
                Stroke = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), StrokeThickness = 1.2,
            }, x + 8, 149);
            Add(c, new Ellipse { Width = 60, Height = 92, Fill = Sheen(left ? 0 : 0.6) }, x, 140);
            Add(c, new Ellipse { Width = 5, Height = 5, Fill = new SolidColorBrush(dark) }, left ? x + 14 : x + 41, 156);
        }
        return c;
    }

    private Canvas DrawEarbuds()
    {
        var c = new Canvas { Width = 240, Height = 240 };
        var body = BodyColor;
        var tip = Luminance(body) > 0.55 ? Shade(body, -0.25) : Color.FromRgb(0x4A, 0x4D, 0x50);

        foreach (var left in new[] { true, false })
        {
            var bud = new Canvas { Width = 110, Height = 130, RenderTransformOrigin = new Point(0.5, 0.5) };
            double inner = left ? 74 : 2;
            Add(bud, new Ellipse { Width = 36, Height = 32, Fill = Gradient(tip, 0.18, -0.2, vertical: true) }, inner, 70);
            Add(bud, new Ellipse { Width = 92, Height = 100, Fill = Gradient(body, 0.25, -0.25, vertical: false, flip: !left) }, 9, 10);
            Add(bud, new Ellipse
            {
                Width = 52, Height = 52,
                Fill = new SolidColorBrush(Shade(body, Luminance(body) > 0.5 ? -0.08 : 0.08)),
                Stroke = new SolidColorBrush(Color.FromArgb(0x38, 255, 255, 255)), StrokeThickness = 1.2,
            }, 29, 34);
            Add(bud, new Ellipse { Width = 92, Height = 100, Fill = Sheen(left ? 0 : 0.7) }, 9, 10);
            Add(bud, new Ellipse { Width = 4, Height = 4, Fill = new SolidColorBrush(Shade(body, -0.5)) }, left ? 26 : 80, 22);

            var bob = new TranslateTransform();
            var turn = new RotateTransform(left ? -12 : 12);
            bud.RenderTransform = new TransformGroup { Children = { turn, bob } };
            var delay = TimeSpan.FromSeconds(left ? 0 : 0.9);
            bob.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-5, 5, TimeSpan.FromSeconds(2.2))
            { BeginTime = delay, AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(left ? -15 : 9, left ? -9 : 15, TimeSpan.FromSeconds(3.1))
            { BeginTime = delay, AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });

            Add(c, bud, left ? 4 : 126, 52);
        }
        return c;
    }

    private static void Add(Canvas c, UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        c.Children.Add(e);
    }

    private static LinearGradientBrush Gradient(Color baseColor, double light, double dark, bool vertical, bool flip = false) =>
        new()
        {
            StartPoint = flip ? new Point(1, 0) : new Point(0, 0),
            EndPoint = vertical ? new Point(flip ? 1 : 0, 1) : (flip ? new Point(0, 1) : new Point(1, 1)),
            GradientStops =
            {
                new GradientStop(Shade(baseColor, light), 0),
                new GradientStop(baseColor, 0.45),
                new GradientStop(Shade(baseColor, dark), 1),
            },
        };

    private static LinearGradientBrush Sheen(double phase)
    {
        var move = new TranslateTransform(-1.4, 0);
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            RelativeTransform = move,
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.30),
                new GradientStop(Color.FromArgb(0x48, 255, 255, 255), 0.5),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.70),
            },
        };
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(6), RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(phase) };
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(-1.4, KeyTime.FromPercent(0)));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1.4, KeyTime.FromPercent(0.35), new SineEase { EasingMode = EasingMode.EaseInOut }));
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.4, KeyTime.FromPercent(1)));
        move.BeginAnimation(TranslateTransform.XProperty, a);
        return brush;
    }

    private static Color Shade(Color c, double amount)
    {
        byte F(byte v) => (byte)Math.Clamp(amount >= 0 ? v + (255 - v) * amount : v * (1 + amount), 0, 255);
        return Color.FromRgb(F(c.R), F(c.G), F(c.B));
    }

    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
}
