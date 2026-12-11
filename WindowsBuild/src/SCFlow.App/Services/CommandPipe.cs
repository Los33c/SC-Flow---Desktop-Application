using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;

namespace SCFlow.App.Services;

public static class CommandPipe
{
    private const string PipeName = "SCFlow.Command";
    private const char Separator = '\u001f';

    public const string Help =
        "SC Flow command line (controls the running SC Flow):\n" +
        "  SCFlow status                     model, battery, noise control (add --json for JSON)\n" +
        "  SCFlow nc on|ambient|wind|off|cycle\n" +
        "  SCFlow ambient <level>            ambient sound at a level\n" +
        "  SCFlow profile <name or number>\n" +
        "  SCFlow eq <preset or saved curve name>\n" +
        "  SCFlow volume <number>|up|down\n" +
        "  SCFlow play|pause|next|previous\n" +
        "  SCFlow connect|disconnect|poweroff\n" +
        "  SCFlow break                      start a breathing break\n" +
        "  SCFlow firmware [probe]           check Sony's server for an update; probe reads the update channel\n" +
        "  SCFlow functions | info [prefix]  diagnostics: advertised functions, status lines\n" +
        "  SCFlow show|mini\n";

    public static void StartServer(Func<string[], Task<string>> handle)
    {
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync().ConfigureAwait(false);
                    using var reader = new StreamReader(server, Encoding.UTF8, false, 1024, leaveOpen: true);
                    await using var writer = new StreamWriter(server, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
                    var line = await reader.ReadLineAsync().ConfigureAwait(false);
                    string reply;
                    try { reply = line == null ? "" : await handle(line.Split(Separator, StringSplitOptions.RemoveEmptyEntries)).ConfigureAwait(false); }
                    catch (Exception ex) { reply = "error: " + ex.Message; }
                    await writer.WriteAsync(reply.Replace("\r", "")).ConfigureAwait(false);
                    server.WaitForPipeDrain();
                }
                catch (IOException) { }
                catch (Exception) { await Task.Delay(1000).ConfigureAwait(false); }
            }
        });
    }

    public static string? Send(string[] args, int timeoutMs = 8000)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            client.Connect(2000);
            using var timeout = new CancellationTokenSource(timeoutMs);
            var request = Encoding.UTF8.GetBytes(string.Join(Separator, args) + "\n");
            client.WriteAsync(request, timeout.Token).AsTask().GetAwaiter().GetResult();
            using var reader = new StreamReader(client, Encoding.UTF8, false, 1024, leaveOpen: true);
            return reader.ReadToEndAsync(timeout.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) { return "error: SC Flow did not answer in time"; }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException) { return null; }
    }

    [DllImport("kernel32.dll")] private static extern bool AttachConsole(int processId);
    [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] private static extern int GetFileType(IntPtr handle);

    public static void Print(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text.TrimEnd('\n') + Environment.NewLine);
        try
        {
            var handle = GetStdHandle(-11);
            if (handle != IntPtr.Zero && handle != new IntPtr(-1) && GetFileType(handle) != 0)
            {
                using var stdout = Console.OpenStandardOutput();
                stdout.Write(bytes, 0, bytes.Length);
                stdout.Flush();
            }
            else if (AttachConsole(-1))
            {
                using var console = new FileStream("CONOUT$", FileMode.Open, FileAccess.Write);
                console.Write(bytes, 0, bytes.Length);
            }
        }
        catch { }
    }
}
