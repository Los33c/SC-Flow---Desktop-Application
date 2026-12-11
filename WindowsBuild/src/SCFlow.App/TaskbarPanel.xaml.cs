using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using SCFlow.App.Controls;
using SCFlow.App.Services;
using SCFlow.App.ViewModels;

namespace SCFlow.App;

public partial class TaskbarPanel : Window
{
    private const double Gap = 8;
    private static readonly TimeSpan ShowDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan LeaveDelay = TimeSpan.FromMilliseconds(350);

    private readonly Window _main;
    private readonly TaskbarHover _hover = new();
    private readonly TaskbarButtonCover _cover = new();
    private Rect _bounds, _button;
    private long _lastInside, _hoverStart;
    private bool _hovering;

    public TaskbarPanel(Window main, MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        _main = main;
        _hover.Cover = _cover.Handle;
        _hover.Checked += OnChecked;
        _cover.Clicked += () =>
        {
            SystemCommands.RestoreWindow(_main);
            _main.Activate();
        };
        _cover.MenuRequested += () => { _hover.IgnoreUntilLeft(); Hide(); };
        main.StateChanged += (_, _) => Follow();
        main.IsVisibleChanged += (_, _) => Follow();
        Follow();
    }

    private void Follow()
    {
        _hover.Enabled = _main.IsVisible && _main.WindowState == WindowState.Minimized;
        if (!_hover.Enabled) { _cover.Hide(); Hide(); }
    }

    private void OnChecked(Point pointer, Rect? button, bool over)
    {
        if (button is { } near) _cover.Cover(near, over);
        else _cover.Hide();

        if (over && button is { } b)
        {
            _lastInside = Environment.TickCount64;
            if (!_hovering) { _hovering = true; _hoverStart = _lastInside; }
            if (!IsVisible && _lastInside - _hoverStart < ShowDelay.TotalMilliseconds) return;
            Place(b);
            if (!IsVisible) Show();
            return;
        }
        _hovering = false;
        if (!IsVisible) return;
        var reach = _bounds;
        reach.Inflate(Gap, Gap);
        if (_button.Top > _bounds.Bottom) reach.Height = _button.Top - reach.Top;
        if (VolumeSlider.IsMouseCaptureWithin || reach.Contains(pointer)) _lastInside = Environment.TickCount64;
        else if (Environment.TickCount64 - _lastInside > LeaveDelay.TotalMilliseconds) Hide();
    }

    private void Place(Rect button)
    {
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).EnsureHandle());
        _button = button;
        var scale = source.CompositionTarget.TransformToDevice;
        double width = Width * scale.M11, height = Height * scale.M22, gap = Gap * scale.M22;
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)(button.X + button.Width / 2), (int)(button.Y + button.Height / 2))).Bounds;
        double left = Math.Clamp(button.X + (button.Width - width) / 2, screen.Left + gap, Math.Max(screen.Left + gap, screen.Right - width - gap));
        double top = button.Top - screen.Top > screen.Height / 2.0 ? button.Top - height - gap : button.Bottom + gap;
        _bounds = new Rect(left, top, width, height);
        SetWindowPos(source.Handle, HwndTopmost, (int)left, (int)top, 0, 0, SwpNoSize | SwpNoActivate);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, GwlExStyle, GetWindowLong(hwnd, GwlExStyle) | WsExToolWindow | WsExNoActivate);
        int on = 1;
        _ = DwmSetWindowAttribute(hwnd, DwmExcludedFromPeek, ref on, sizeof(int));
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!App.IsExiting) { e.Cancel = true; Hide(); }
        else { _hover.Enabled = false; _cover.Close(); }
        base.OnClosing(e);
    }

    private const int DwmExcludedFromPeek = 12;
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    private const int GwlExStyle = -20, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;
    private const uint SwpNoSize = 0x1, SwpNoActivate = 0x10;
    private static readonly IntPtr HwndTopmost = -1;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
