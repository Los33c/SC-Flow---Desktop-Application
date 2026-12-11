using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SCFlow.App.Controls;

public sealed class OverlayWindow : Window
{
    private const int GwlExStyle = -20, WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    private readonly TextBlock _title = new() { FontSize = 12.5, Opacity = 0.75, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _text = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
    private readonly DispatcherTimer _hide;

    public OverlayWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        var panel = new StackPanel();
        panel.Children.Add(_title);
        panel.Children.Add(_text);
        var border = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(28, 14, 28, 16), Child = panel, MinWidth = 220 };
        border.SetResourceReference(Border.BackgroundProperty, "Sc.Card");
        border.SetResourceReference(Border.BorderBrushProperty, "Sc.Outline");
        border.BorderThickness = new Thickness(1);
        border.SetResourceReference(TextElement.ForegroundProperty, "Sc.Text");
        Content = border;
        _hide = new DispatcherTimer(TimeSpan.FromSeconds(1.8), DispatcherPriority.Normal, (_, _) => FadeOut(), Dispatcher) { IsEnabled = false };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, GwlExStyle, GetWindowLong(hwnd, GwlExStyle) | WsExTransparent | WsExToolWindow | WsExNoActivate);
    }

    public void ShowMessage(string title, string text)
    {
        _title.Text = title;
        _title.Visibility = title.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _text.Text = text;
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        Show();
        UpdateLayout();
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Bottom - ActualHeight - 72;
        _hide.Stop();
        _hide.Start();
    }

    private void FadeOut()
    {
        _hide.Stop();
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
        fade.Completed += (_, _) => { if (!_hide.IsEnabled) Hide(); };
        BeginAnimation(OpacityProperty, fade);
    }
}
