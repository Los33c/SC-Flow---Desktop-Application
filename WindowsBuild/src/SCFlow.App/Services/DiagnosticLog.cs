using System.Diagnostics;
using System.IO;
using System.Text;

namespace SCFlow.App.Services;

public static class DiagnosticLog
{
    private const long MaxBytes = 20L * 1024 * 1024;
    private static readonly object Gate = new();
    private static StreamWriter? _writer;
    private static string _day = "";
    private static bool _full;

    public static readonly string Folder = Path.Combine(AppSettings.Folder, "logs");

    public static bool Enabled { get; set; } = true;

    public static void Write(string kind, string text)
    {
        if (!Enabled) return;
        try
        {
            var now = DateTime.Now;
            lock (Gate)
            {
                var w = Open(now);
                if (w == null || _full) return;
                if (w.BaseStream.Length > MaxBytes)
                {
                    _full = true;
                    w.WriteLine($"{now:HH:mm:ss.fff} -- log is full for today ({MaxBytes / 1024 / 1024} MB); nothing more is written");
                    w.Flush();
                    return;
                }
                w.WriteLine($"{now:HH:mm:ss.fff} {kind,-2} {text.Replace("\r", "").Replace("\n", "\n                ")}");
                w.Flush();
            }
        }
        catch { }
    }

    public static void Error(string where, Exception ex) => Write("!!", $"{where}: {ex}");

    public static void Start(string[] args)
    {
        if (!Enabled) return;
        try
        {
            foreach (var f in new DirectoryInfo(Folder).Exists ? new DirectoryInfo(Folder).GetFiles("scflow-*.log") : [])
                if (f.LastWriteTime < DateTime.Now.AddDays(-7)) f.Delete();
        }
        catch { }
        var p = Process.GetCurrentProcess();
        Write("--", $"SC Flow started (pid {p.Id}, {typeof(DiagnosticLog).Assembly.GetName().Version}, .NET {Environment.Version}" +
                    $"{(args.Length > 0 ? ", args: " + string.Join(' ', args) : "")})");
    }

    private static StreamWriter? Open(DateTime now)
    {
        string day = now.ToString("yyyyMMdd");
        if (_writer != null && day == _day) return _writer;
        _writer?.Dispose();
        _writer = null;
        _full = false;
        Directory.CreateDirectory(Folder);
        var fs = new FileStream(Path.Combine(Folder, $"scflow-{day}.log"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _writer = new StreamWriter(fs, new UTF8Encoding(false));
        _day = day;
        return _writer;
    }
}
