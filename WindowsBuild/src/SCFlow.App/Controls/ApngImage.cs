using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SCFlow.App.Controls;

public sealed class ApngImage : Image
{
    public static readonly DependencyProperty SourcePathProperty = DependencyProperty.Register(
        nameof(SourcePath), typeof(string), typeof(ApngImage), new PropertyMetadata(null, (d, _) => ((ApngImage)d).Reload()));

    public static readonly DependencyProperty LoopProperty = DependencyProperty.Register(
        nameof(Loop), typeof(bool), typeof(ApngImage), new PropertyMetadata(false));

    public int MaxDecodeSize { get; set; } = 420;

    public string? SourcePath { get => (string?)GetValue(SourcePathProperty); set => SetValue(SourcePathProperty, value); }
    public bool Loop { get => (bool)GetValue(LoopProperty); set => SetValue(LoopProperty, value); }

    private readonly DispatcherTimer _timer;
    private ApngAnimation? _anim;
    private int _index;
    private int _playsLeft;
    private int _loadToken;

    public ApngImage()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Render) { };
        _timer.Tick += Advance;
        Unloaded += (_, _) => Stop();
        IsVisibleChanged += (_, _) => { if (!IsVisible) _timer.Stop(); else if (_anim is { Frames.Count: > 1 }) _timer.Start(); };
    }

    private void Stop()
    {
        _timer.Stop();
        _anim = null;
        Source = null;
    }

    private async void Reload()
    {
        _timer.Stop();
        int token = ++_loadToken;
        var path = SourcePath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) { _anim = null; Source = null; return; }

        ApngAnimation? anim = null;
        try
        {
            var bytes = await File.ReadAllBytesAsync(path);
            anim = await Task.Run(() => ApngDecoder.Decode(bytes, MaxDecodeSize));
        }
        catch { anim = null; }

        if (token != _loadToken) return;
        _anim = anim;
        if (anim == null || anim.Frames.Count == 0) { Source = null; return; }

        _index = 0;
        _playsLeft = anim.PlayCount <= 0 ? int.MaxValue : anim.PlayCount;
        Source = anim.Frames[0].Image;
        if (anim.Frames.Count > 1 && IsVisible) ScheduleNext();
    }

    private void ScheduleNext()
    {
        _timer.Interval = _anim!.Frames[_index].Delay;
        _timer.Start();
    }

    private void Advance(object? sender, EventArgs e)
    {
        _timer.Stop();
        if (_anim is not { Frames.Count: > 1 }) return;

        _index++;
        if (_index >= _anim.Frames.Count)
        {
            bool loopForever = _playsLeft == int.MaxValue;
            if (!loopForever && _playsLeft > 0) _playsLeft--;
            if (Loop || loopForever || _playsLeft > 0)
                _index = 0;
            else
            {
                _index = _anim.Frames.Count - 1;
                Source = _anim.Frames[_index].Image;
                return;
            }
        }

        Source = _anim.Frames[_index].Image;
        ScheduleNext();
    }
}
