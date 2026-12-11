using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using SCFlow.App.Services;

namespace SCFlow.App.ViewModels;

public sealed record DayBar(string Label, double Height, string Tip, bool IsToday);
public sealed record Badge(string Name, string Description, bool Earned);

public sealed partial class MainViewModel
{
    private static HistoryStore History => HistoryStore.Current;
    private DispatcherTimer? _minuteTimer;
    private int _unsavedMinutes, _listenedSinceBreak, _idleMinutes;
    private bool _handsFreeWarned;

    private void InitExtras()
    {
        _minuteTimer = new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => OnMinute(), _ui);
        _automationTimer = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, (_, _) => EvaluateRules(), _ui);
        Profiles.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ProfileNames));
    }

    private void OnMinute()
    {
        if (!IsConnected || _headset == null)
        {
            if (_listenedSinceBreak > 0 && ++_idleMinutes >= 10) _listenedSinceBreak = 0;
            return;
        }
        _idleMinutes = 0;
        History.AddListeningMinute(CurrentLevelDb());
        if (LowestBattery is { } pct) History.AddBattery(pct, IsCharging);
        if (++_unsavedMinutes >= 5) { History.Save(); _unsavedMinutes = 0; }
        _listenedSinceBreak++;
        CheckRefreshReminder();
        CheckHandsFree();
        RaiseActivity();
    }

    private int? CurrentLevelDb()
    {
        var info = _headset?.Infos.ToArray().FirstOrDefault(i => i.Key.StartsWith("t2x:sl:", StringComparison.Ordinal) &&
                                                               i.Key.EndsWith(":level", StringComparison.Ordinal));
        return info != null && LevelText().Match(info.Text) is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;
    }

    [GeneratedRegex(@"^(\d+) dB$")]
    private static partial Regex LevelText();

    private void RaiseActivity()
    {
        foreach (var n in new[] { nameof(ActivityToday), nameof(ActivityWeek), nameof(ActivityTotal), nameof(ActivityDays), nameof(DayBars),
                     nameof(ActivityCounters), nameof(Badges), nameof(BatteryEstimate), nameof(BatteryPoints), nameof(HasBatteryHistory),
                     nameof(ExposureText), nameof(ExposurePercent), nameof(HasExposure) })
            OnPropertyChanged(n);
    }

    public void RefreshActivity() => RaiseActivity();

    private static string Duration(double minutes)
    {
        int m = (int)Math.Round(minutes);
        return m < 60 ? $"{m} min" : m % 60 == 0 ? $"{m / 60} h" : $"{m / 60} h {m % 60} min";
    }

    public string ActivityToday => Duration(History.Today.ListeningMinutes);
    public string ActivityWeek => Duration(History.LastDays(7).Sum(d => d.Stats.ListeningMinutes));
    public string ActivityTotal => Duration(History.TotalMinutes);
    public string ActivityDays
    {
        get
        {
            int days = History.DaysUsed, streak = History.Streak;
            return days == 0 ? "No listening recorded yet."
                : $"Used on {days} day{(days == 1 ? "" : "s")}" + (streak > 1 ? $" · {streak} days in a row" : "");
        }
    }

    public IReadOnlyList<DayBar> DayBars
    {
        get
        {
            var days = History.LastDays(14).ToList();
            double max = Math.Max(30, days.Max(d => d.Stats.ListeningMinutes));
            return days.Select(d => new DayBar(d.Day.ToString("ddd")[..2], Math.Max(2, 110 * d.Stats.ListeningMinutes / max),
                $"{d.Day:dddd d MMM}: {Duration(d.Stats.ListeningMinutes)}", d.Day == DateTime.Today)).ToList();
        }
    }

    public string ActivityCounters
    {
        get
        {
            var all = History.Days.Values;
            return $"{all.Sum(d => d.Sessions)} connections · {all.Sum(d => d.NoiseControlChanges)} noise changes · " +
                   $"{all.Sum(d => d.EqChanges)} EQ changes · {all.Sum(d => d.ProfilesApplied)} profiles applied";
        }
    }

    public IReadOnlyList<Badge> Badges
    {
        get
        {
            var all = History.Days.Values;
            double hours = History.TotalMinutes / 60;
            int longest = LongestStreak();
            return
            [
                new("First listen", "Connect and listen for a minute", History.TotalMinutes >= 1),
                new("10 hours", "Listen for 10 hours in total", hours >= 10),
                new("100 hours", "Listen for 100 hours in total", hours >= 100),
                new("Week streak", "Listen 7 days in a row", longest >= 7),
                new("Regular", "Use your headphones on 30 days", History.DaysUsed >= 30),
                new("Sound shaper", "Change the equalizer 10 times", all.Sum(d => d.EqChanges) >= 10),
                new("Mode switcher", "Change noise control 25 times", all.Sum(d => d.NoiseControlChanges) >= 25),
                new("Scene setter", "Apply profiles 10 times", all.Sum(d => d.ProfilesApplied) >= 10),
            ];
        }
    }

    private static int LongestStreak()
    {
        int best = 0, run = 0;
        DateTime? previous = null;
        foreach (var key in History.Days.Where(d => d.Value.ListeningMinutes >= 1).Select(d => d.Key).OrderBy(k => k))
        {
            if (!DateTime.TryParse(key, out var day)) continue;
            run = previous is { } p && (day - p).Days == 1 ? run + 1 : 1;
            best = Math.Max(best, run);
            previous = day;
        }
        return best;
    }

    public string BatteryEstimate
    {
        get
        {
            if (!IsConnected || LowestBattery is not { } pct) return "Connect your headphones to see how long the battery lasts.";
            if (IsCharging) return $"Charging · {pct}%";
            return History.HoursLeft(pct) is { } hours
                ? $"About {Duration(hours * 60)} left ({pct}%, about {History.DrainPerHour:0.#}% per hour)"
                : $"{pct}% · time left shows after about 30 minutes of use.";
        }
    }

    public bool HasBatteryHistory => History.Battery.Count(s => s.Time > DateTime.Now.AddHours(-24)) >= 2;

    public PointCollection BatteryPoints
    {
        get
        {
            var now = DateTime.Now;
            var points = new PointCollection();
            foreach (var s in History.Battery.Where(s => s.Time > now.AddHours(-24)))
                points.Add(new Point(600 * (1 - (now - s.Time).TotalHours / 24), 100 - s.Percent));
            points.Freeze();
            return points;
        }
    }

    private IEnumerable<DayStats> ExposureWeek => History.LastDays(7).Select(d => d.Stats);
    public bool HasExposure => ExposureWeek.Any(d => d.LevelMinutes > 0);
    public double ExposurePercent => Math.Min(100, 100 * ExposureWeek.Sum(d => d.DoseMinutes) / HistoryStore.WeeklyDoseMinutes);

    public string ExposureText
    {
        get
        {
            if (!HasExposure)
                return "Nothing measured yet. Only headphones with Safe listening report this, while music plays.";
            var week = ExposureWeek.ToList();
            double percent = 100 * week.Sum(d => d.DoseMinutes) / HistoryStore.WeeklyDoseMinutes;
            double minutes = week.Sum(d => d.LevelMinutes), average = week.Sum(d => d.LevelSum) / Math.Max(1, minutes);
            string verdict = percent >= 100 ? "Over the safe limit: turn it down." : percent >= 80 ? "Close to the safe limit." : "Within the safe limit.";
            return $"{verdict} Last 7 days: {percent:0}% of the weekly safe amount · average {average:0} dB over {Duration(minutes)}.";
        }
    }

    private static readonly int[] RefreshMinutes = [90, 60, 30];
    public IReadOnlyList<string> RefreshFrequencyOptions { get; } = ["Every 90 minutes", "Every 60 minutes", "Every 30 minutes"];
    public IReadOnlyList<string> RefreshContentOptions { get; } =
        ["Just a notification", "Breathing: in 4 s, out 4 s", "Breathing: in 4 s, out 6 s"];

    public bool RefreshReminder
    {
        get => Settings.RefreshReminder;
        set { Settings.RefreshReminder = value; Settings.Save(); _listenedSinceBreak = 0; OnPropertyChanged(); }
    }
    public int RefreshFrequency { get => Settings.RefreshFrequency; set { Settings.RefreshFrequency = Math.Clamp(value, 0, 2); Settings.Save(); OnPropertyChanged(); } }
    public int RefreshContent { get => Settings.RefreshContent; set { Settings.RefreshContent = Math.Clamp(value, 0, 2); Settings.Save(); OnPropertyChanged(); } }

    public RelayCommand StartBreakCommand => _startBreak ??= new RelayCommand(() => { StartBreak(); return Task.CompletedTask; });
    private RelayCommand? _startBreak;

    private void CheckRefreshReminder()
    {
        if (!Settings.RefreshReminder) return;
        int due = RefreshMinutes[Math.Clamp(Settings.RefreshFrequency, 0, 2)];
        if (_listenedSinceBreak < due) return;
        Notification?.Invoke("Time to refresh", $"You've been listening for {Duration(_listenedSinceBreak)}. Take a short break.", false);
        StartBreak(fromReminder: true);
    }

    public void StartBreak(bool fromReminder = false)
    {
        _listenedSinceBreak = 0;
        if (fromReminder && Settings.RefreshContent == 0) return;
        BreathingRequested?.Invoke(4, Settings.RefreshContent == 2 ? 6 : 4);
    }

    public bool WarnHandsFree { get => Settings.WarnHandsFree; set { Settings.WarnHandsFree = value; Settings.Save(); OnPropertyChanged(); } }

    private void CheckHandsFree()
    {
        if (!Settings.WarnHandsFree || SelectedDevice?.Name is not { Length: > 0 } name) return;
        _ = Task.Run(() =>
        {
            try
            {
                bool handsFree = AudioEndpoints.Default() is { IsHandsFree: true } d && d.Name.Contains(name, StringComparison.OrdinalIgnoreCase);
                _ui.BeginInvoke(() =>
                {
                    if (handsFree && !_handsFreeWarned)
                        Notification?.Invoke("Low-quality audio mode", $"Music sounds muffled because an app is using the {name} microphone. " +
                            "Close that app or pick another microphone in it.", true);
                    _handsFreeWarned = handsFree;
                });
            }
            catch { }
        });
    }
}
