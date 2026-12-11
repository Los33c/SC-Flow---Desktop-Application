using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;

namespace SCFlow.App.Services;

public sealed class TaskbarHover
{
    private const int Near = 500;
    private const int LookUpEveryMs = 700;

    private readonly DispatcherTimer _timer;
    private IntPtr _taskbar;
    private Rect? _button;
    private long _lookedUpAt;
    private bool _lookingUp, _ignored;

    public event Action<Point, Rect?, bool>? Checked;

    public TaskbarHover() =>
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Input, (_, _) => Check(), Dispatcher.CurrentDispatcher) { IsEnabled = false };

    public bool Enabled
    {
        get => _timer.IsEnabled;
        set { if (value != _timer.IsEnabled) { Forget(); _ignored = false; _timer.IsEnabled = value; } }
    }

    public IntPtr Cover { get; set; }

    public void IgnoreUntilLeft() => _ignored = true;

    private void Forget() { _taskbar = IntPtr.Zero; _button = null; _lookedUpAt = 0; }

    private void Check()
    {
        bool pressed = (GetAsyncKeyState(0x01) | GetAsyncKeyState(0x02)) != 0;
        if (!GetCursorPos(out var p)) return;
        var at = new Point(p.X, p.Y);

        var window = RootAt(p);
        bool covered = window != IntPtr.Zero && window == Cover;
        var taskbar = covered ? _taskbar : IsTaskbar(window) ? window : TaskbarNear(p);
        if (taskbar != _taskbar) { Forget(); _taskbar = taskbar; }
        if (taskbar != IntPtr.Zero && !_lookingUp && Environment.TickCount64 - _lookedUpAt > LookUpEveryMs) _ = LookUpAsync(taskbar);

        bool over = _button is { } b && b.Contains(at) && (covered || window == taskbar);
        if (!over) _ignored = false;
        else if (pressed && !covered) _ignored = true;

        bool report = _button is { } button && !_ignored && (covered || !pressed) && IsInView(button);
        Checked?.Invoke(at, report ? _button : null, report && over);
    }

    private async Task LookUpAsync(IntPtr taskbar)
    {
        _lookingUp = true;
        try
        {
            var found = await Task.Run(() => FindButton(taskbar));
            if (Enabled && _taskbar == taskbar) _button = found;
        }
        finally { _lookingUp = false; _lookedUpAt = Environment.TickCount64; }
    }

    private static Rect? FindButton(IntPtr taskbar)
    {
        string path = Environment.ProcessPath ?? "", file = "\\" + System.IO.Path.GetFileName(path);
        Rect? byName = null;
        try
        {
            var wanted = new CacheRequest();
            wanted.Add(AutomationElement.AutomationIdProperty);
            wanted.Add(AutomationElement.BoundingRectangleProperty);
            using (wanted.Activate())
            {
                var buttons = AutomationElement.FromHandle(taskbar).FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                foreach (AutomationElement button in buttons)
                {
                    var (id, bounds) = (button.Cached.AutomationId, button.Cached.BoundingRectangle);
                    if (bounds.IsEmpty) continue;
                    if (id.EndsWith(path, StringComparison.OrdinalIgnoreCase)) return bounds;
                    if (id.EndsWith(file, StringComparison.OrdinalIgnoreCase)) byName = bounds;
                }
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException) { }
        return byName;
    }

    private static bool IsInView(Rect button)
    {
        int y = (int)(button.Y + button.Height / 2);
        return IsTaskbar(RootAt(new NativePoint { X = (int)button.Left - 4, Y = y })) || IsTaskbar(RootAt(new NativePoint { X = (int)button.Right + 4, Y = y }));
    }

    private static IntPtr TaskbarNear(NativePoint p)
    {
        var screen = MonitorFromPoint(p, 2 );
        foreach (var name in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            for (var bar = FindWindowEx(0, 0, name, null); bar != IntPtr.Zero; bar = FindWindowEx(0, bar, name, null))
                if (MonitorFromWindow(bar, 2) == screen && GetWindowRect(bar, out var r) &&
                    p.X > r.Left - Near && p.X < r.Right + Near && p.Y > r.Top - Near && p.Y < r.Bottom + Near) return bar;
        return IntPtr.Zero;
    }

    private static IntPtr RootAt(NativePoint p) => GetAncestor(WindowFromPoint(p), 2 );

    private static bool IsTaskbar(IntPtr window)
    {
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        return name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint p);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(NativePoint p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect r);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(NativePoint p, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string name, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
}
