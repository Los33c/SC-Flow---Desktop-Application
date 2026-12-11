using System.IO;
using System.Text.Json;

namespace SCFlow.App.Services;

public sealed class DayStats
{
    public double ListeningMinutes { get; set; }
    public int Sessions { get; set; }
    public int NoiseControlChanges { get; set; }
    public int EqChanges { get; set; }
    public int ProfilesApplied { get; set; }
    public double LevelMinutes { get; set; }
    public double LevelSum { get; set; }
    public double DoseMinutes { get; set; }
}

public sealed class BatterySample
{
    public DateTime Time { get; set; }
    public int Percent { get; set; }
    public bool Charging { get; set; }
}

public sealed class HistoryStore
{
    public Dictionary<string, DayStats> Days { get; set; } = new();
    public List<BatterySample> Battery { get; set; } = new();
    public double DrainPerHour { get; set; }

    public const double WeeklyDoseMinutes = 40 * 60;

    private static readonly string FilePath = Path.Combine(AppSettings.Folder, "history.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private const int MaxBatterySamples = 3000, MaxDays = 800;

    public static HistoryStore Current { get; } = Load();

    private static HistoryStore Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<HistoryStore>(File.ReadAllText(FilePath), Json) ?? new HistoryStore();
        }
        catch { }
        return new HistoryStore();
    }

    public static string Key(DateTime day) => day.ToString("yyyy-MM-dd");

    public DayStats Today
    {
        get
        {
            string key = Key(DateTime.Now);
            if (!Days.TryGetValue(key, out var d)) Days[key] = d = new DayStats();
            return d;
        }
    }

    public DayStats? Day(DateTime day) => Days.GetValueOrDefault(Key(day));

    public IEnumerable<(DateTime Day, DayStats Stats)> LastDays(int count)
    {
        var today = DateTime.Today;
        for (int i = count - 1; i >= 0; i--)
        {
            var day = today.AddDays(-i);
            yield return (day, Day(day) ?? new DayStats());
        }
    }

    public double TotalMinutes => Days.Values.Sum(d => d.ListeningMinutes);
    public int DaysUsed => Days.Values.Count(d => d.ListeningMinutes >= 1);

    public int Streak
    {
        get
        {
            var day = DateTime.Today;
            if ((Day(day)?.ListeningMinutes ?? 0) < 1) day = day.AddDays(-1);
            int n = 0;
            while ((Day(day)?.ListeningMinutes ?? 0) >= 1) { n++; day = day.AddDays(-1); }
            return n;
        }
    }

    public void AddListeningMinute(int? levelDb)
    {
        var d = Today;
        d.ListeningMinutes += 1;
        if (levelDb is { } db and > 0)
        {
            d.LevelMinutes += 1;
            d.LevelSum += db;
            d.DoseMinutes += Math.Pow(10, (db - 80) / 10.0);
        }
    }

    public void AddBattery(int percent, bool charging)
    {
        var now = DateTime.Now;
        if (Battery.Count > 0 && Battery[^1] is { } last && last.Percent == percent && last.Charging == charging &&
            now - last.Time < TimeSpan.FromMinutes(10)) return;
        Battery.Add(new BatterySample { Time = now, Percent = percent, Charging = charging });
        if (Battery.Count > MaxBatterySamples) Battery.RemoveRange(0, Battery.Count - MaxBatterySamples);

        if (DischargeRun() is { } run && run.Hours >= 0.4 && run.Drop >= 3)
        {
            double rate = run.Drop / run.Hours;
            if (rate is > 0.5 and < 60) DrainPerHour = DrainPerHour <= 0 ? rate : DrainPerHour * 0.7 + rate * 0.3;
        }
    }

    private (double Hours, int Drop)? DischargeRun()
    {
        if (Battery.Count < 2 || Battery[^1].Charging) return null;
        int i = Battery.Count - 1;
        while (i > 0 && !Battery[i - 1].Charging && Battery[i - 1].Percent >= Battery[i].Percent &&
               Battery[i].Time - Battery[i - 1].Time < TimeSpan.FromMinutes(15)) i--;
        if (i == Battery.Count - 1) return null;
        return ((Battery[^1].Time - Battery[i].Time).TotalHours, Battery[i].Percent - Battery[^1].Percent);
    }

    public double? HoursLeft(int percent) => DrainPerHour > 0 ? percent / DrainPerHour : null;

    public void Save()
    {
        if (AppSettings.SuppressSave) return;
        try
        {
            if (Days.Count > MaxDays)
                foreach (var key in Days.Keys.OrderBy(k => k).Take(Days.Count - MaxDays).ToList()) Days.Remove(key);
            Directory.CreateDirectory(AppSettings.Folder);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch { }
    }
}
