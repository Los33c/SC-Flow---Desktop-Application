using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace SCFlow.App.Controls;

public sealed class TaskbarButtonCover : Window
{
    public event Action? Clicked;
    public event Action? MenuRequested;

    public TaskbarButtonCover()
    {
        Title = "SC Flow taskbar button";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Content = _highlight;
        Background = new SolidColorBrush(Color.FromArgb(0x01, 0x80, 0x80, 0x80));
    }

    private readonly Border _highlight = new()
    {
        CornerRadius = new CornerRadius(4), Margin = new Thickness(2, 4, 2, 4), Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
        Visibility = Visibility.Hidden,
    };

    public IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

    public void Cover(Rect button, bool highlight)
    {
        SetWindowPos(Handle, -1 , (int)button.X, (int)button.Y, (int)button.Width, (int)button.Height, 0x10 );
        _highlight.Visibility = highlight ? Visibility.Visible : Visibility.Hidden;
        if (!IsVisible) Show();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, -20 , GetWindowLong(hwnd, -20) | 0x80 | 0x08000000 );
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Clicked?.Invoke();

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        Hide();
        MenuRequested?.Invoke();
        mouse_event(0x08 , 0, 0, 0, 0);
        mouse_event(0x10 , 0, 0, 0, 0);
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, int data, nuint extra);
}
