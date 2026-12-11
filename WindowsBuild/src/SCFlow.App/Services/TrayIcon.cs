using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using SCFlow.App.ViewModels;
using SCFlow.Protocol.Device;
using Forms = System.Windows.Forms;

namespace SCFlow.App.Services;

public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly MainViewModel _vm;
    private readonly Action _showWindow;
    private readonly Action _exit;
    private readonly Action _toggleMini;
    private IntPtr _hIcon;
    private string _lastIconKey = "";

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);

    public TrayIcon(MainViewModel vm, Action showWindow, Action exit, Action toggleMini)
    {
        _toggleMini = toggleMini;
        _vm = vm;
        _showWindow = showWindow;
        _exit = exit;
        _icon = new Forms.NotifyIcon { Visible = true, ContextMenuStrip = new Forms.ContextMenuStrip() };
        _icon.ContextMenuStrip.Opening += (_, _) => BuildMenu();
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) _showWindow(); };
        _icon.BalloonTipClicked += (_, _) => _showWindow();
        vm.PropertyChanged += (_, _) => Update();
        Update();
    }

    public void Notify(string title, string text, bool warning = false) =>
        _icon.ShowBalloonTip(5000, title, text, warning ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info);

    private void Update()
    {
        string tip = _vm.IsConnected ? $"{_vm.ModelName}\n{_vm.BatteryText}\n{_vm.NoiseControlText}" : "SC Flow: not connected";
        _icon.Text = tip.Length > 127 ? tip[..127] : tip;

        int? pct = _vm.IsConnected ? _vm.LowestBattery : null;
        string key = $"{_vm.IsConnected}|{pct}|{_vm.IsCharging}";
        if (key == _lastIconKey) return;
        _lastIconKey = key;
        SetIcon(DrawIcon(pct, _vm.IsCharging));
    }

    private void SetIcon(Bitmap bmp)
    {
        var h = bmp.GetHicon();
        _icon.Icon = Icon.FromHandle(h);
        if (_hIcon != IntPtr.Zero) DestroyIcon(_hIcon);
        _hIcon = h;
        bmp.Dispose();
    }

    private static Bitmap DrawIcon(int? percent, bool charging)
    {
        var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        if (percent is not { } p)
        {
            using var pen = new Pen(Color.FromArgb(200, 200, 200), 3);
            g.DrawArc(pen, 5, 4, 22, 22, 180, 180);
            using var b = new SolidBrush(Color.FromArgb(200, 200, 200));
            g.FillRectangle(b, 3, 15, 6, 12);
            g.FillRectangle(b, 23, 15, 6, 12);
            return bmp;
        }
        var color = charging ? Color.FromArgb(0, 120, 212) : p <= 10 ? Color.FromArgb(196, 43, 28) : p <= 20 ? Color.FromArgb(202, 80, 16) : Color.FromArgb(16, 124, 16);
        using (var bg = new SolidBrush(color)) g.FillEllipse(bg, 0, 0, 32, 32);
        string text = p >= 100 ? "F" : p.ToString();
        using var font = new Font("Segoe UI", text.Length > 1 ? 13f : 16f, FontStyle.Bold, GraphicsUnit.Pixel);
        var size = g.MeasureString(text, font);
        g.DrawString(text, font, Brushes.White, (32 - size.Width) / 2 + 1, (32 - size.Height) / 2 + 1);
        return bmp;
    }

    private void BuildMenu()
    {
        var m = _icon.ContextMenuStrip!;
        m.Items.Clear();
        if (_vm.IsConnected)
        {
            m.Items.Add(new Forms.ToolStripMenuItem($"{_vm.ModelName} · {_vm.BatteryText}") { Enabled = false });
            m.Items.Add(new Forms.ToolStripSeparator());
            if (_vm.HasNcAsm)
            {
                if (_vm.HasNcOption) AddMode("Noise cancelling", NcAsmModeKind.NoiseCancelling);
                if (_vm.HasWindOption) AddMode("Wind noise reduction", NcAsmModeKind.NoiseCancelling, wind: true);
                if (_vm.HasAmbientOption) AddMode("Ambient sound", NcAsmModeKind.Ambient);
                AddMode("Off", NcAsmModeKind.Off);
                m.Items.Add(new Forms.ToolStripSeparator());
            }
        }
        if (_vm.Profiles.Count > 0)
        {
            var profiles = new Forms.ToolStripMenuItem("Profiles") { Enabled = _vm.IsConnected };
            int i = 1;
            foreach (var p in _vm.Profiles)
            {
                string keys = GlobalHotkeys.Actions.FirstOrDefault(a => a.Id == $"profile:{i}") is { } action ? GlobalHotkeys.KeysFor(action) : "";
                var item = new Forms.ToolStripMenuItem(p.Name) { ShortcutKeyDisplayString = keys };
                var profile = p;
                item.Click += (_, _) => _ = App.Run(() => _vm.ApplyProfileAsync(profile));
                profiles.DropDownItems.Add(item);
                i++;
            }
            m.Items.Add(profiles);
            m.Items.Add(new Forms.ToolStripSeparator());
        }
        if (_vm.IsConnected) m.Items.Add("Disconnect", null, (_, _) => _vm.DisconnectCommand.Execute(null));
        else m.Items.Add(_vm.AutoConnectTargetName is { } n ? $"Connect to {n}" : "Connect", null, (_, _) => _ = App.Run(_vm.ConnectToLastAsync));
        m.Items.Add("Mini panel", null, (_, _) => _toggleMini());
        m.Items.Add("Breathing break", null, (_, _) => _vm.StartBreak());
        m.Items.Add("Open SC Flow", null, (_, _) => _showWindow());
        m.Items.Add("Exit", null, (_, _) => _exit());

        void AddMode(string text, NcAsmModeKind mode, bool wind = false)
        {
            var item = new Forms.ToolStripMenuItem(text) { Checked = _vm.CurrentNcMode == mode && _vm.IsWindNoiseReduction == wind };
            item.Click += (_, _) => _vm.SetNoiseControl(mode, wind);
            m.Items.Add(item);
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        if (_hIcon != IntPtr.Zero) DestroyIcon(_hIcon);
    }
}
