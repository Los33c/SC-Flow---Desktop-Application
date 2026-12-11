using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Microsoft.Windows.Widgets;
using Microsoft.Windows.Widgets.Providers;
using SCFlow.App.Services;

namespace SCFlow.Widgets;

[ComVisible(true), ComDefaultInterface(typeof(IWidgetProvider)), Guid(Program.ProviderClsid)]
public sealed partial class WidgetProvider : IWidgetProvider, IWidgetProvider2
{
    public void CreateWidget(WidgetContext context) => Board.Created(context);
    public void DeleteWidget(string widgetId, string customState) => Board.Deleted(widgetId);
    public void OnActionInvoked(WidgetActionInvokedArgs args) => Board.Pressed(args.WidgetContext, args.Verb);
    public void OnWidgetContextChanged(WidgetContextChangedArgs args) => Board.Resized(args.WidgetContext);
    public void Activate(WidgetContext context) => Board.SetActive(context, true);
    public void Deactivate(string widgetId) => Board.SetInactive(widgetId);
    public void OnCustomizationRequested(WidgetCustomizationRequestedArgs args) => Board.Customize(args.WidgetContext);
}

internal static class Board
{
    private sealed class Pinned
    {
        public required string Id;
        public CardSize Size;
        public string DeviceId = "", DeviceName = "", Message = "", LastSent = "";
        public long MessageUntil;
        public bool Active, Picking;
    }

    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(2);
    private const int MessageMs = 8000;
    private static readonly object Gate = new();
    private static readonly Dictionary<string, Pinned> Widgets = new();
    private static readonly SemaphoreSlim Line = new(1, 1);
    private static Timer? _timer;
    private static WidgetState? _state;
    private static bool _running;

    public static readonly ManualResetEvent Empty = new(false);

    public static void Recover()
    {
        foreach (var info in WidgetManager.GetDefault().GetWidgetInfos() ?? [])
        {
            var w = Find(info.WidgetContext);
            try
            {
                if (JsonNode.Parse(info.CustomState) is JsonObject saved)
                    lock (Gate) { w.DeviceId = (string?)saved["id"] ?? ""; w.DeviceName = (string?)saved["name"] ?? ""; }
            }
            catch (Exception) { }
        }
        Refresh();
    }

    public static void Created(WidgetContext context) { Find(context); Refresh(); }

    public static void Deleted(string id)
    {
        lock (Gate)
        {
            Widgets.Remove(id);
            UpdateTimer();
            if (Widgets.Count == 0) Empty.Set();
        }
    }

    public static void Resized(WidgetContext context) { Find(context); Draw(); }

    public static void SetActive(WidgetContext context, bool active)
    {
        var w = Find(context);
        lock (Gate) { w.Active = active; UpdateTimer(); }
        Refresh();
    }

    public static void SetInactive(string id)
    {
        lock (Gate)
        {
            if (Widgets.TryGetValue(id, out var w)) w.Active = w.Picking = false;
            UpdateTimer();
        }
    }

    public static void Customize(WidgetContext context)
    {
        var w = Find(context);
        lock (Gate) w.Picking = true;
        Refresh();
    }

    public static void Pressed(WidgetContext context, string verb)
    {
        var w = Find(context);
        int colon = verb.IndexOf(':');
        string name = colon < 0 ? verb : verb[..colon], value = colon < 0 ? "" : verb[(colon + 1)..];
        switch (name)
        {
            case WidgetCards.OpenVerb:
                Task.Run(() => OpenSCFlow(w));
                return;
            case WidgetCards.DonePickingVerb:
                lock (Gate) w.Picking = false;
                Draw();
                return;
            case WidgetCards.PickVerb:
                lock (Gate)
                {
                    w.Picking = false;
                    w.Message = "";
                    w.DeviceId = value;
                    w.DeviceName = _state?.Devices.Find(d => d.Id == value)?.Name ?? "";
                }
                Draw();
                return;
        }
        string device;
        lock (Gate) { device = w.DeviceId; w.Message = ""; }
        if (device.Length == 0) return;
        Task.Run(async () =>
        {
            await AskAsync(w, value.Length > 0 ? ["widget", device, name, value] : ["widget", device, name]);
            if (name is "play" or "pause" or "next" or "previous" or "eq" or "profile") { await Task.Delay(700); await AskAsync(null, ["widget"]); }
        });
    }

    private static Pinned Find(WidgetContext context)
    {
        lock (Gate)
        {
            Empty.Reset();
            if (!Widgets.TryGetValue(context.Id, out var w)) Widgets[context.Id] = w = new Pinned { Id = context.Id, Active = context.IsActive };
            w.Size = context.Size switch { WidgetSize.Small => CardSize.Small, WidgetSize.Large => CardSize.Large, _ => CardSize.Medium };
            UpdateTimer();
            return w;
        }
    }

    private static void UpdateTimer()
    {
        bool on = Widgets.Values.Any(w => w.Active);
        if (on) _timer ??= new Timer(_ => { if (Line.CurrentCount > 0) Refresh(); }, null, PollEvery, PollEvery);
        else { _timer?.Dispose(); _timer = null; }
    }

    private static void Refresh() => Task.Run(() => AskAsync(null, ["widget"]));

    private static async Task AskAsync(Pinned? asker, string[] command)
    {
        await Line.WaitAsync();
        try
        {
            string? reply = SCFlowRunning() ? CommandPipe.Send(command) : null;
            lock (Gate)
            {
                _running = reply != null;
                if (reply != null && WidgetState.Parse(reply) is { } state)
                {
                    _state = state;
                    AssignDevices(state);
                }
                else if (reply != null && asker != null)
                {
                    asker.Message = reply.StartsWith("error: ", StringComparison.Ordinal) ? reply[7..] : "SC Flow didn't understand. Restart it to finish updating.";
                    asker.MessageUntil = Environment.TickCount64 + MessageMs;
                }
            }
            Draw();
        }
        catch (Exception ex) { Trace.WriteLine(ex); }
        finally { Line.Release(); }
    }

    private static void AssignDevices(WidgetState state)
    {
        foreach (var w in Widgets.Values)
        {
            if (w.DeviceId.Length == 0 && state.Devices.Count > 0)
                w.DeviceId = (state.Devices.Find(d => Widgets.Values.All(o => o.DeviceId != d.Id)) ?? state.Devices[0]).Id;
            if (state.Devices.Find(d => d.Id == w.DeviceId) is { } device) w.DeviceName = device.Name;
        }
    }

    private static void Draw()
    {
        lock (Gate)
        {
            foreach (var w in Widgets.Values)
            {
                if (w.Message.Length > 0 && Environment.TickCount64 > w.MessageUntil) w.Message = "";
                string card = w.Picking ? WidgetCards.BuildPicker(_running ? _state : null, w.DeviceId)
                    : WidgetCards.Build(new CardInput(w.DeviceId, w.DeviceName, w.Size, _state, _running, w.Message));
                string saved = new JsonObject { ["id"] = w.DeviceId, ["name"] = w.DeviceName }.ToJsonString();
                if (card + saved == w.LastSent) continue;
                try
                {
                    WidgetManager.GetDefault().UpdateWidget(new WidgetUpdateRequestOptions(w.Id) { Template = card, Data = "{}", CustomState = saved });
                    w.LastSent = card + saved;
                }
                catch (Exception ex) { Trace.WriteLine(ex); }
            }
        }
    }

    private static bool SCFlowRunning()
    {
        if (!Mutex.TryOpenExisting(@"Local\SCFlow.SingleInstance", out var running)) return false;
        running.Dispose();
        return true;
    }

    private static async Task OpenSCFlow(Pinned w)
    {
        if (SCFlowRunning()) { CommandPipe.Send(["show"]); return; }
        string exe = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "SCFlow.exe"));
        if (!File.Exists(exe))
        {
            lock (Gate) { w.Message = $"SC Flow isn't at {exe}."; w.MessageUntil = Environment.TickCount64 + MessageMs; }
            Draw();
            return;
        }
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{exe}\"") { UseShellExecute = false })?.Dispose();
        for (int i = 0; i < 10 && !SCFlowRunning(); i++) await Task.Delay(1000);
        Refresh();
    }
}
