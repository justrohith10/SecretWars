using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DoomsdayLauncher;

public sealed class SessionRecord
{
    public string BuildName { get; set; } = "";
    public DateTime StartedUtc { get; set; }
    public DateTime EndedUtc { get; set; }
    public double DurationSeconds { get; set; }
    public double AvgFps { get; set; }
    public double MinFps { get; set; }
    public double MaxFps { get; set; }
    public double AvgFrameMs { get; set; }
    public List<double> FpsSamples { get; set; } = new();
}

public sealed record BuildCompareSummary(
    string BuildName,
    int Sessions,
    double TotalMinutes,
    double AvgFps,
    double MinFps,
    double MaxFps,
    double AvgFrameMs,
    List<double> TimelineSamples);

public static class BenchmarkStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly Regex FpsRx = new(@"(\d+(?:\.\d+)?)\s*fps(?:,\s*(\d+(?:\.\d+)?)\s*ms/frame)?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<SessionRecord> Load(string jsonPath)
    {
        try
        {
            if (!File.Exists(jsonPath)) return new List<SessionRecord>();
            var raw = File.ReadAllText(jsonPath);
            return JsonSerializer.Deserialize<List<SessionRecord>>(raw) ?? new List<SessionRecord>();
        }
        catch { return new List<SessionRecord>(); }
    }

    public static void Save(string jsonPath, List<SessionRecord> records)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(jsonPath)!);
            File.WriteAllText(jsonPath, JsonSerializer.Serialize(records, JsonOpts));
        }
        catch { }
    }

    public static SessionRecord? ParsePlayLog(string logPath, string buildName, DateTime startedUtc, DateTime endedUtc)
    {
        if (!File.Exists(logPath)) return null;
        var fpsList = new List<double>();
        var msList = new List<double>();
        try
        {
            using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sr = new StreamReader(fs);
            string? line;
            while ((line = sr.ReadLine()) != null)
            {
                var m = FpsRx.Match(line);
                if (!m.Success) continue;
                if (double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double fps) && fps > 0.1 && fps < 1000)
                {
                    fpsList.Add(fps);
                    if (m.Groups[2].Success && double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms))
                        msList.Add(ms);
                    else
                        msList.Add(1000.0 / fps);
                }
            }
        }
        catch { return null; }

        if (fpsList.Count == 0) return null;

        // Downsample timeline to max 60 points for clean graphing
        var timeline = new List<double>();
        if (fpsList.Count <= 60)
        {
            timeline.AddRange(fpsList);
        }
        else
        {
            for (int i = 0; i < 60; i++)
            {
                int idx = (int)Math.Round(i * (fpsList.Count - 1) / 59.0);
                timeline.Add(fpsList[idx]);
            }
        }

        double dur = Math.Max((endedUtc - startedUtc).TotalSeconds, fpsList.Count * 5.0);
        return new SessionRecord
        {
            BuildName = buildName,
            StartedUtc = startedUtc,
            EndedUtc = endedUtc,
            DurationSeconds = dur,
            AvgFps = Math.Round(fpsList.Average(), 1),
            MinFps = Math.Round(fpsList.Min(), 1),
            MaxFps = Math.Round(fpsList.Max(), 1),
            AvgFrameMs = Math.Round(msList.Average(), 2),
            FpsSamples = timeline
        };
    }

    public static List<BuildCompareSummary> Summarize(List<SessionRecord> records)
    {
        return records
            .Where(r => !string.IsNullOrWhiteSpace(r.BuildName)
                && r.AvgFps > 0
                && (r.BuildName.StartsWith("Vodka", StringComparison.OrdinalIgnoreCase)
                    || r.BuildName.StartsWith("VIctory Suspect", StringComparison.OrdinalIgnoreCase)
                    || r.BuildName.StartsWith("larp-more-better", StringComparison.OrdinalIgnoreCase)))
            .GroupBy(r => r.BuildName)
            .Select(g =>
            {
                var lastTimeline = g.OrderBy(x => x.StartedUtc).Last().FpsSamples;
                return new BuildCompareSummary(
                    g.Key,
                    g.Count(),
                    Math.Round(g.Sum(x => x.DurationSeconds) / 60.0, 1),
                    Math.Round(g.Average(x => x.AvgFps), 1),
                    Math.Round(g.Min(x => x.MinFps), 1),
                    Math.Round(g.Max(x => x.MaxFps), 1),
                    Math.Round(g.Average(x => x.AvgFrameMs), 2),
                    lastTimeline);
            })
            .OrderByDescending(s => s.AvgFps)
            .ToList();
    }
}
