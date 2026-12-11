using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using SCFlow.App.Services;
using SCFlow.App.ViewModels;

namespace SCFlow.App;

public partial class MiniWindow : Window
{
    private readonly Action _openMain;

    public MiniWindow(MainViewModel vm, Action openMain)
    {
        InitializeComponent();
        DataContext = vm;
        _openMain = openMain;
        var s = AppSettings.Current;
        if (s.MiniLeft is { } l && s.MiniTop is { } t &&
            l > SystemParameters.VirtualScreenLeft - 50 && t > SystemParameters.VirtualScreenTop - 50 &&
            l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60)
        {
            Left = l; Top = t;
        }
        else
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - Width - 24;
            Top = area.Bottom - 300;
        }
    }

    public void Toggle()
    {
        if (IsVisible) Hide();
        else { Show(); Activate(); }
    }

    private void Drag_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        DragMove();
        AppSettings.Current.MiniLeft = Left;
        AppSettings.Current.MiniTop = Top;
        AppSettings.Current.Save();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Hide();
    private void Open_Click(object sender, RoutedEventArgs e) => _openMain();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!App.IsExiting) { e.Cancel = true; Hide(); }
        base.OnClosing(e);
    }
}
