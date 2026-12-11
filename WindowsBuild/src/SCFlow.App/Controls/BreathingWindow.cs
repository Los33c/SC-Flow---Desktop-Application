using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SCFlow.App.Controls;

public sealed class BreathingWindow : Window
{
    private readonly int _inhale, _exhale, _cycles;
    private readonly ScaleTransform _scale = new(0.55, 0.55);
    private readonly TextBlock _phase = new() { FontSize = 22, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _count = new() { FontSize = 13, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
    private readonly DispatcherTimer _timer;
    private int _cycle, _secondsLeft;
    private bool _inhaling;

    public BreathingWindow(int inhaleSeconds, int exhaleSeconds)
    {
        _inhale = inhaleSeconds;
        _exhale = exhaleSeconds;
        _cycles = Math.Max(4, 60 / (inhaleSeconds + exhaleSeconds));

        Title = "Breathing break";
        Width = 360; Height = 440;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var circle = new Ellipse { Width = 200, Height = 200, RenderTransform = _scale, RenderTransformOrigin = new Point(0.5, 0.5), Opacity = 0.9 };
        circle.SetResourceReference(Shape.FillProperty, "Sc.Accent");
        var close = new Button { Content = "End break", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0), Padding = new Thickness(18, 6, 18, 6) };
        close.Click += (_, _) => Close();
        var heading = new TextBlock
        {
            Text = $"Take a moment to refresh · {inhaleSeconds}-{exhaleSeconds}", FontSize = 13, Opacity = 0.75,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10),
        };
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(heading);
        panel.Children.Add(new Grid { Height = 210, Children = { circle } });
        panel.Children.Add(_phase);
        panel.Children.Add(_count);
        panel.Children.Add(close);
        var border = new Border { CornerRadius = new CornerRadius(24), Padding = new Thickness(24), Child = panel, BorderThickness = new Thickness(1) };
        border.SetResourceReference(Border.BackgroundProperty, "Sc.Card");
        border.SetResourceReference(Border.BorderBrushProperty, "Sc.Outline");
        border.SetResourceReference(TextElement.ForegroundProperty, "Sc.Text");
        border.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Content = border;

        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => Tick(), Dispatcher) { IsEnabled = false };
        Loaded += (_, _) => { StartPhase(inhale: true); _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    private void StartPhase(bool inhale)
    {
        _inhaling = inhale;
        _secondsLeft = inhale ? _inhale : _exhale;
        if (inhale) _cycle++;
        _phase.Text = inhale ? "Breathe in" : "Breathe out";
        UpdateCount();
        var grow = new DoubleAnimation(inhale ? 1.0 : 0.55, TimeSpan.FromSeconds(_secondsLeft))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    private void UpdateCount() => _count.Text = $"{_secondsLeft} · breath {_cycle} of {_cycles}";

    private void Tick()
    {
        if (--_secondsLeft > 0) { UpdateCount(); return; }
        if (_inhaling) StartPhase(inhale: false);
        else if (_cycle >= _cycles) Close();
        else StartPhase(inhale: true);
    }
}
