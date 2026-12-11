using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SCFlow.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Sandbox = e.Args.Contains("--sandbox");
        if (Sandbox) { Services.AppSettings.SuppressSave = true; Services.DiagnosticLog.Enabled = false; }

        DispatcherUnhandledException += (_, args) =>
        {
            Services.DiagnosticLog.Error("Unhandled error on the window thread (kept running)", args.Exception);
            ReportError(args.Exception);
            args.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Services.DiagnosticLog.Error("Unobserved background task error", args.Exception);
            args.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Services.DiagnosticLog.Write("!!", $"FATAL unhandled error (terminating={args.IsTerminating}): {args.ExceptionObject}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Services.DiagnosticLog.Write("--", $"exit (code {Environment.ExitCode})");
        SessionEnding += (_, args) => Services.DiagnosticLog.Write("--", $"Windows session ending ({args.ReasonSessionEnding})");
        string scope = Sandbox ? ".Sandbox" : "";

        _single = new Mutex(true, @"Local\SCFlow.SingleInstance" + scope, out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SCFlow.Show" + scope);
        if (!first && e.Args.Contains("--restart"))
        {
            try { first = _single.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (AbandonedMutexException) { first = true; }
        }

        var command = e.Args.Where(a => a is not ("--tray" or "--restart" or "--sandbox") && !a.StartsWith("--shots=", StringComparison.Ordinal)).ToArray();
        if (command.Length > 0)
        {
            bool help = command[0].TrimStart('-', '/').ToLowerInvariant() is "help" or "h" or "?";
            string reply = help ? Services.CommandPipe.Help
                : first ? "SC Flow is not running. Start it first, then send commands."
                : Services.CommandPipe.Send(command) ?? "SC Flow is running but did not answer.";
            Services.CommandPipe.Print(reply);
            Shutdown(reply.StartsWith("error", StringComparison.Ordinal) || (first && !help) ? 1 : 0);
            return;
        }
        if (!first)
        {
            _showSignal.Set();
            Shutdown();
            return;
        }

        Services.DiagnosticLog.Start(e.Args);
        ApplyTheme();
        SystemEvents.UserPreferenceChanged += (_, args) =>
        {
            if (args.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
                Dispatcher.BeginInvoke(ApplyTheme);
        };

        bool startHidden = e.Args.Contains("--tray") && Services.AppSettings.Current.StartMinimized;
        var window = new MainWindow();
        MainWindow = window;
        if (!startHidden) window.Show();
        if (Sandbox && e.Args.FirstOrDefault(a => a.StartsWith("--shots=", StringComparison.Ordinal)) is { } shots)
            Dispatcher.BeginInvoke(() => window.SaveScreenshotsAsync(shots[8..]), System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        var signal = _showSignal;
        new Thread(() =>
        {
            while (signal.WaitOne()) Dispatcher.BeginInvoke(window.ShowFromTray);
        }) { IsBackground = true }.Start();
    }

    public static bool Sandbox { get; private set; }

    private Mutex? _single;
    private EventWaitHandle? _showSignal;
    private bool? _themeIsLight;

    public static event Action? ThemeChanged;

    private void ApplyTheme()
    {
        bool light = IsWindowsAppThemeLight();
        if (_themeIsLight == light) return;
        _themeIsLight = light;

#pragma warning disable WPF0001
        ThemeMode = light ? ThemeMode.Light : ThemeMode.Dark;
#pragma warning restore WPF0001

        var merged = Resources.MergedDictionaries;
        foreach (var old in merged.Where(d => d.Source?.OriginalString.Contains("Themes/Light") == true
                                           || d.Source?.OriginalString.Contains("Themes/Dark") == true).ToList())
            merged.Remove(old);
        merged.Add(new ResourceDictionary { Source = new Uri($"Themes/{(light ? "Light" : "Dark")}.xaml", UriKind.Relative) });
        ApplyAccent();
        ThemeChanged?.Invoke();
    }

    private static Color? _accentSeed;
    private static ResourceDictionary? _accentOverrides;

    public static Color? AccentSeed => _accentSeed;

    public static void SetAccentSeed(Color? seed)
    {
        if (seed == _accentSeed) return;
        _accentSeed = seed;
        if (Current is App app) { app.ApplyAccent(); ThemeChanged?.Invoke(); }
    }

    public static ResourceDictionary? AccentOverridesFor(ResourceDictionary theme) =>
        _accentSeed is Color seed ? Services.SeedPalette.BuildOverrides(theme, seed) : null;

    private void ApplyAccent()
    {
        var merged = Resources.MergedDictionaries;
        if (_accentOverrides != null) merged.Remove(_accentOverrides);
        _accentOverrides = null;
        var theme = merged.LastOrDefault(d => d.Source?.OriginalString.Contains("Themes/Light") == true
                                           || d.Source?.OriginalString.Contains("Themes/Dark") == true);
        if (theme != null && AccentOverridesFor(theme) is { } overrides)
        {
            _accentOverrides = overrides;
            merged.Add(overrides);
        }
    }

    private static bool IsWindowsAppThemeLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v != 0;
        }
        catch { return false; }
    }

    public static bool IsExiting { get; set; }

    public static async Task Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex)
        {
            Services.DiagnosticLog.Error("Command failed", ex);
            ReportError(ex);
        }
    }

    public static void ReportError(Exception ex)
    {
        var msg = ex is AggregateException { InnerException: { } inner } ? inner.Message : ex.Message;
        Current?.Dispatcher.BeginInvoke(() =>
        {
            if (Current?.MainWindow?.DataContext is ViewModels.MainViewModel vm) vm.Status = "⚠ " + msg;
        });
    }
}
