using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using SCFlow.App.Services;
using SCFlow.App.ViewModels;

namespace SCFlow.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private TrayIcon? _tray;
    private GlobalHotkeys? _hotkeys;
    private bool _trayHintShown;
    private Controls.OverlayWindow? _overlay;
    private Controls.BreathingWindow? _breathing;
    private MiniWindow? _mini;
    private readonly TaskbarPanel _taskbarPanel;

    public MainWindow()
    {
        InitializeComponent();
        _vm = (MainViewModel)DataContext;
        RestorePlacement();

        ((INotifyCollectionChanged)_vm.Log).CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Add && LogList.Items.Count > 0 && IsVisible)
                LogList.ScrollIntoView(LogList.Items[^1]);
        };

        _tray = new TrayIcon(_vm, ShowFromTray, ExitApp, ToggleMiniPanel);
        _taskbarPanel = new TaskbarPanel(this, _vm);
        _vm.Notification += (title, text, warn) => _tray?.Notify(title, text, warn);
        _vm.ShowWindowRequested += ShowFromTray;
        _vm.Overlay += (title, text) => (_overlay ??= new Controls.OverlayWindow()).ShowMessage(title, text);
        _vm.MiniPanelRequested += ToggleMiniPanel;
        _vm.BreathingRequested += ShowBreathing;
        _vm.ExitRequested += ExitApp;
        if (!App.Sandbox) CommandPipe.StartServer(_vm.ExecuteCommandAsync);

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.SonyHeaderBrush) or nameof(MainViewModel.SonyHeaderIsDark)) ApplySonyHeader();
            else if (e.PropertyName is nameof(MainViewModel.SonySourceColor) && _vm.SonySourceColor != App.AccentSeed) ApplySonyAccent();
        };
        ApplySonyAccent();

        _hotkeys = new GlobalHotkeys(this);
        _hotkeys.Triggered += _vm.RunAction;
        ApplyHotkeys(AppSettings.Current.HotkeysEnabled);
        _vm.HotkeysToggled += ApplyHotkeys;

        Dispatcher.BeginInvoke(async () =>
        {
            await App.Run(_vm.RefreshDevicesAsync);
            if (!App.Sandbox) await App.Run(_vm.StartAutoConnectAsync);
        });
    }

    private void ApplyHotkeys(bool on)
    {
        _hotkeys!.Enable(on);
        _vm.HotkeyStatus = !on ? "Keyboard shortcuts are off."
            : _hotkeys.Conflicts.Count == 0 ? "Profile shortcuts follow the order of the profile list."
            : $"Not available (already used by another program): {string.Join(", ", _hotkeys.Conflicts)}.";
    }

    private void HotkeyBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: HotkeyRowViewModel row }) return;
        var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        if (key == System.Windows.Input.Key.Tab) return;
        e.Handled = true;
        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        if (modifiers == System.Windows.Input.ModifierKeys.None &&
            key is System.Windows.Input.Key.Back or System.Windows.Input.Key.Delete or System.Windows.Input.Key.Escape)
            row.Keys = "";
        else if (GlobalHotkeys.Describe(key, modifiers) is { } keys) row.Keys = keys;
    }

    private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Tabs)) return;
        _vm.AutomationTabOpen = ReferenceEquals(Tabs.SelectedItem, AutomationTab);
        if (ReferenceEquals(Tabs.SelectedItem, ActivityTab)) _vm.RefreshActivity();
    }

    private void MiniPanel_Click(object sender, RoutedEventArgs e) => ToggleMiniPanel();

    public async Task SaveScreenshotsAsync(string folder)
    {
        try
        {
            System.IO.Directory.CreateDirectory(folder);
            if (Environment.GetEnvironmentVariable("SCFLOW_SHOT_FIRMWARE") is { Length: > 0 } fw) _vm.LoadFirmwareFile(fw);
            await Task.Delay(1500);
            for (int i = 0; i < Tabs.Items.Count; i++)
            {
                Tabs.SelectedIndex = i;
                await Task.Delay(400);
                Save(this, $"tab{i}");
                if ((Tabs.SelectedItem as TabItem)?.Content is ScrollViewer scroll && scroll.ScrollableHeight > 0)
                {
                    scroll.ScrollToEnd();
                    await Task.Delay(300);
                    Save(this, $"tab{i}-end");
                }
            }
            ToggleMiniPanel();
            ShowBreathing(4, 6);
            (_overlay ??= new Controls.OverlayWindow()).ShowMessage("WH-1000XM5", "Ambient sound 12");
            await Task.Delay(1200);
            Save(_mini!, "mini");
            _taskbarPanel.Show();
            await Task.Delay(300);
            Save(_taskbarPanel, "taskbar");
            Save(_breathing!, "breathing");
            Save(_overlay, "overlay");
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "widget.json"), await _vm.ExecuteCommandAsync(["widget"]));
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "done.txt"), "ok");
        }
        catch (Exception ex) { System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "error.txt"), ex.ToString()); }
        ExitApp();

        void Save(Window w, string name)
        {
            var root = (FrameworkElement)w.Content;
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var visual = new System.Windows.Media.DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(w.Background is System.Windows.Media.SolidColorBrush { Color.A: > 0 } bg ? bg : System.Windows.Media.Brushes.Gray, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                dc.DrawRectangle(new System.Windows.Media.VisualBrush(root) { Stretch = System.Windows.Media.Stretch.None, AlignmentX = System.Windows.Media.AlignmentX.Left, AlignmentY = System.Windows.Media.AlignmentY.Top }, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            bmp.Render(visual);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using var file = System.IO.File.Create(System.IO.Path.Combine(folder, name + ".png"));
            encoder.Save(file);
        }
    }

    private void ToggleMiniPanel() => (_mini ??= new MiniWindow(_vm, ShowFromTray)).Toggle();

    private void ShowBreathing(int inhale, int exhale)
    {
        if (_breathing != null) { _breathing.Activate(); return; }
        _breathing = new Controls.BreathingWindow(inhale, exhale);
        _breathing.Closed += (_, _) => _breathing = null;
        _breathing.Show();
    }

    private bool? _headerDark;

    private void ApplySonyHeader(bool force = false)
    {
        var dark = _vm.SonyHeaderIsDark;
        if (force || dark != _headerDark)
        {
            _headerDark = dark;
            var merged = HeaderPanel.Resources.MergedDictionaries;
            merged.Clear();
            if (dark is bool d)
            {
                var palette = new ResourceDictionary { Source = new Uri($"Themes/{(d ? "Dark" : "Light")}.xaml", UriKind.Relative) };
                merged.Add(palette);
                if (App.AccentOverridesFor(palette) is { } accent) merged.Add(accent);
            }
            HeaderVisual.RefreshTheme();
        }

        if (_vm.SonyHeaderBrush is { } brush) HeaderPanel.Background = brush;
        else HeaderPanel.SetResourceReference(Border.BackgroundProperty, "Sc.HeaderBrush");
    }

    private void ApplySonyAccent()
    {
        App.SetAccentSeed(_vm.SonySourceColor);
        ApplySonyHeader(force: true);
    }

    private void UsbFileList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (UsbFileList.SelectedItem is { } item && _vm.UsbPlayCommand.CanExecute(item)) _vm.UsbPlayCommand.Execute(item);
    }

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true; Topmost = false;
    }

    private void ExitApp()
    {
        App.IsExiting = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        SavePlacement();
        if (!App.IsExiting && AppSettings.Current.CloseToTray)
        {
            e.Cancel = true;
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _tray?.Notify("SC Flow is still running", "It's in the notification area. Right-click the icon for quick controls, or choose Exit to quit.");
            }
            return;
        }
        base.OnClosing(e);
    }

    protected override async void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        HistoryStore.Current.Save();
        _overlay?.Close();
        _breathing?.Close();
        _mini?.Close();
        _taskbarPanel.Close();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _tray = null;
        try { if (_vm.DisconnectCommand.CanExecute(null)) await _vm.DisconnectCommand.ExecuteAsync(); } catch { }
        Application.Current.Shutdown();
    }

    private void RestorePlacement()
    {
        var s = AppSettings.Current;
        if (s.WindowWidth is { } w && w > 400 && s.WindowHeight is { } h && h > 300)
        {
            Width = w; Height = h;
        }
        if (s.WindowLeft is { } l && s.WindowTop is { } t &&
            l > SystemParameters.VirtualScreenLeft - 50 && t > SystemParameters.VirtualScreenTop - 50 &&
            l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = l; Top = t;
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    private void SavePlacement()
    {
        var s = AppSettings.Current;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (r.Width > 0 && !double.IsInfinity(r.Width))
        {
            s.WindowLeft = r.Left; s.WindowTop = r.Top; s.WindowWidth = r.Width; s.WindowHeight = r.Height;
        }
        s.WindowMaximized = WindowState == WindowState.Maximized;
        s.Save();
    }
}
