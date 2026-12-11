using System.Windows;
using System.Windows.Controls;

namespace SCFlow.App;

public static class InputDialog
{
    public static string? Ask(string title, string prompt, bool secret)
    {
        var label = new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        Control input = secret ? new PasswordBox() : new TextBox();
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0), Children = { ok, cancel },
        };
        var window = new Window
        {
            Title = title, Width = 380, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Owner = Application.Current?.MainWindow,
            Content = new StackPanel { Margin = new Thickness(16), Children = { label, input, buttons } },
        };
        ok.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) => input.Focus();
        if (window.ShowDialog() != true) return null;
        return input is PasswordBox pb ? pb.Password : ((TextBox)input).Text;
    }
}
