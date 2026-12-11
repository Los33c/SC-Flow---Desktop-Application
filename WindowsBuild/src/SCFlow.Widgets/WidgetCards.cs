using System.Text.Json;
using System.Text.Json.Nodes;
using SCFlow.App.Services;

namespace SCFlow.Widgets;

public enum CardSize { Small, Medium, Large }

public sealed record CardInput(string DeviceId, string DeviceName, CardSize Size, WidgetState? State, bool Running, string Message = "");

public static class WidgetCards
{
    public const string OpenVerb = "open", PickVerb = "pick", DonePickingVerb = "done";

    public static string Build(CardInput input)
    {
        var device = input.State?.Devices.Find(d => d.Id == input.DeviceId);
        string name = device?.Name ?? (input.DeviceName.Length > 0 ? input.DeviceName : "Headphones");
        if (!input.Running)
            return Notice(name, "SC Flow isn't running.", input.Message, Button("Open SC Flow", OpenVerb, on: true));
        if (device == null)
            return Notice(name, input.DeviceId.Length == 0 ? "Connect your headphones in SC Flow once to see them here."
                : "SC Flow no longer knows these headphones. Pick others in this widget's ⋯ menu, under Customize.", input.Message,
                Button("Open SC Flow", OpenVerb, on: true));
        if (device.Connecting) return Notice(name, "Connecting…", input.Message);
        if (!device.Connected || input.State!.Live is not { } live)
        {
            var other = input.State!.Devices.Find(d => d.Connected);
            string text = device.Failed ? "Couldn't connect. Check that they are on and near this PC."
                : other != null ? $"Not connected. SC Flow is using {other.Name}; connecting switches to these."
                : "Not connected.";
            return Notice(name, text, input.Message, Button("Connect", "connect", on: true));
        }
        return Controls(name, live, input);
    }

    public static string BuildPicker(WidgetState? state, string currentId)
    {
        var body = new JsonArray(Text("Headphones for this widget", weight: "Bolder"));
        if (state == null || state.Devices.Count == 0)
            body.Add(Text(state == null ? "Open SC Flow to choose." : "Connect your headphones in SC Flow once to see them here.", subtle: true, wrap: true));
        else
            foreach (var d in state.Devices.Take(5))
                body.Add(Row("Small", Button(d.Name, $"{PickVerb}:{d.Id}", on: d.Id == currentId)));
        body.Add(Row("Medium", Button("Done", DonePickingVerb)));
        return Card(body);
    }

    private static string Controls(string name, WidgetLive live, CardInput input)
    {
        var body = new JsonArray(new JsonObject
        {
            ["type"] = "ColumnSet",
            ["columns"] = new JsonArray(
                Column("stretch", Text(name, weight: "Bolder")),
                Column("auto", Text(live.Battery, color: live.BatteryLow ? "Attention" : null))),
        });

        var modes = input.Size == CardSize.Large ? live.Modes : live.Modes.Where(m => m.Id is not ("stable" or "wind") || m.On).ToList();
        if (modes.Count > 0)
            foreach (var row in modes.Chunk(modes.Count > 3 ? 2 : 3))
                body.Add(Row("Small", row.Select(m => Button(m.Id == "on" && row.Length > 2 ? "NC" : m.Name, "nc:" + m.Id, m.On, m.Name)).ToArray()));
        if (input.Message.Length > 0) body.Add(Text(input.Message, color: "Attention", wrap: true, small: true));
        if (input.Size == CardSize.Small)
        {
            if (modes.Count == 0 && live.Volume is { } only) body.Add(Stepper("Volume", only, "volume"));
            return Card(body);
        }

        if (live.Ambient is { } ambient && live.Modes.Any(m => m is { Id: "ambient", On: true })) body.Add(Stepper("Ambient", ambient, "ambient"));
        if (live.Volume is { } volume) body.Add(Stepper("Volume", volume, "volume"));
        if (live.HasPlayback)
        {
            if (input.Size == CardSize.Large)
            {
                string track = string.Join(" — ", new[] { live.Track, live.Artist }.Where(s => s.Length > 0));
                body.Add(Text(track.Length > 0 ? track : "Nothing playing", subtle: true, small: true));
            }
            body.Add(Row("Small", Button("Previous", "previous"), live.Playing ? Button("Pause", "pause") : Button("Play", "play"), Button("Next", "next")));
        }
        if (input.Size == CardSize.Large)
        {
            if (live.Equalizer is { } eq)
                body.Add(Labelled("Equalizer", eq.Length > 0 ? eq : "—", Button("‹", "eq:-1", label: "Previous equalizer preset"), Button("›", "eq:1", label: "Next equalizer preset")));
            if (live.Profiles.Count > 0)
                body.Add(Row("Small", live.Profiles.Take(3).Select(p => Button(p, "profile:" + p, label: $"Apply profile {p}")).ToArray()));
            body.Add(Row("Small", Button("Open SC Flow", OpenVerb), Button("Disconnect", "disconnect")));
        }
        return Card(body);
    }

    private static string Notice(string title, string text, string message, params JsonObject[] buttons)
    {
        var body = new JsonArray(Text(title, weight: "Bolder"), Text(message.Length > 0 ? message : text, subtle: message.Length == 0,
            color: message.Length > 0 ? "Attention" : null, wrap: true, small: true));
        if (buttons.Length > 0) body.Add(Row("Small", buttons));
        return Card(body);
    }

    private static string Card(JsonArray body) => new JsonObject
    {
        ["type"] = "AdaptiveCard",
        ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
        ["version"] = "1.5",
        ["body"] = body,
    }.ToJsonString();

    private static JsonObject Stepper(string label, WidgetRange range, string verb)
    {
        int step = Math.Max(1, (range.Max - range.Min) / 15);
        return Labelled(label, $"{range.Value}/{range.Max}", Button("−", $"{verb}:-{step}", label: $"{label} down"), Button("+", $"{verb}:{step}", label: $"{label} up"));
    }

    private static JsonObject Labelled(string label, string value, params JsonObject[] buttons)
    {
        var columns = new JsonArray(Column("stretch", Text(label, subtle: true, small: true), Text(value, tight: true)));
        foreach (var b in buttons) { b["width"] = "44px"; columns.Add(b); }
        return new JsonObject { ["type"] = "ColumnSet", ["spacing"] = "Small", ["columns"] = columns };
    }

    private static JsonObject Row(string spacing, params JsonObject[] buttons)
    {
        var columns = new JsonArray();
        foreach (var b in buttons) columns.Add(b);
        return new JsonObject { ["type"] = "ColumnSet", ["spacing"] = spacing, ["columns"] = columns };
    }

    private static JsonObject Button(string text, string verb, bool on = false, string? label = null)
    {
        var caption = Text(text, weight: on ? "Bolder" : null);
        caption["horizontalAlignment"] = "Center";
        var column = Column("stretch", caption);
        column["style"] = on ? "accent" : "emphasis";
        column["minHeight"] = "32px";
        column["verticalContentAlignment"] = "Center";
        column["selectAction"] = new JsonObject { ["type"] = "Action.Execute", ["verb"] = verb, ["title"] = Literal((label ?? text) + (on ? " (on)" : "")) };
        return column;
    }

    private static JsonObject Column(string width, params JsonObject[] items)
    {
        var list = new JsonArray();
        foreach (var i in items) list.Add(i);
        return new JsonObject { ["type"] = "Column", ["width"] = width, ["items"] = list };
    }

    private static JsonObject Text(string text, string? weight = null, string? color = null, bool subtle = false, bool wrap = false, bool small = false, bool tight = false)
    {
        var t = new JsonObject { ["type"] = "TextBlock", ["text"] = Literal(text), ["wrap"] = wrap };
        if (weight != null) t["weight"] = weight;
        if (color != null) t["color"] = color;
        if (subtle) t["isSubtle"] = true;
        if (small) t["size"] = "Small";
        if (tight) t["spacing"] = "None";
        return t;
    }

    private static string Literal(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length + 4);
        foreach (char c in text)
        {
            if (c is '{' && sb.Length > 0 && sb[^1] == '$') sb.Append(' ');
            if (c is '*' or '_' or '[' or ']' or '\\') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }
}
