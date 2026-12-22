using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace DoomsdayLauncher;

public sealed record PcSpecs(string CpuName, int CpuCores, double RamGb, string GpuName, string GpuVendor, double VramGb, int RtxSeries)
{
    public string Summary => $"{CpuName} ({CpuCores} threads) · {RamGb:F0} GB RAM · {GpuName} ({VramGb:F1} GB VRAM)";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    public static PcSpecs Detect()
    {
        string cpu = "Unknown CPU";
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            if (k?.GetValue("ProcessorNameString") is string s && !string.IsNullOrWhiteSpace(s))
                cpu = Regex.Replace(s.Trim(), @"\s+", " ");
        }
        catch { }

        double ramGb = 16;
        try
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
                ramGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
        }
        catch { }

        string bestGpu = "Unknown GPU";
        double bestVramGb = 0;
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls != null)
            {
                foreach (var sub in cls.GetSubKeyNames())
                {
                    if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                    using var gk = cls.OpenSubKey(sub);
                    var desc = gk?.GetValue("DriverDesc")?.ToString();
                    if (string.IsNullOrWhiteSpace(desc)) continue;
                    if (desc.Contains("Basic Display", StringComparison.OrdinalIgnoreCase)) continue;

                    double vram = 0;
                    var qw = gk?.GetValue("HardwareInformation.qwMemorySize");
                    if (qw is long l && l > 0) vram = l / (1024.0 * 1024.0 * 1024.0);
                    else if (qw is byte[] b && b.Length >= 8)
                    {
                        ulong u = BitConverter.ToUInt64(b, 0);
                        if (u > 0) vram = u / (1024.0 * 1024.0 * 1024.0);
                    }
                    else if (gk?.GetValue("HardwareInformation.MemorySize") is int mi && mi > 0)
                    {
                        vram = (uint)mi / (1024.0 * 1024.0 * 1024.0);
                    }

                    bool isDiscrete = desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
                                   || desc.Contains("GeForce", StringComparison.OrdinalIgnoreCase)
                                   || desc.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase)
                                   || desc.Contains("Arc", StringComparison.OrdinalIgnoreCase);
                    double score = vram + (isDiscrete ? 100 : 0);
                    double bestScore = bestVramGb + (bestGpu.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || bestGpu.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase) ? 100 : 0);
                    if (bestGpu == "Unknown GPU" || score > bestScore)
                    {
                        bestGpu = desc.Trim();
                        bestVramGb = vram;
                    }
                }
            }
        }
        catch { }

        string vendor = bestGpu.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || bestGpu.Contains("GeForce", StringComparison.OrdinalIgnoreCase) || bestGpu.Contains("RTX", StringComparison.OrdinalIgnoreCase)
            ? "NVIDIA"
            : bestGpu.Contains("AMD", StringComparison.OrdinalIgnoreCase) || bestGpu.Contains("Radeon", StringComparison.OrdinalIgnoreCase)
                ? "AMD"
                : bestGpu.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? "Intel" : "Unknown";

        int rtxSeries = 0;
        var m = Regex.Match(bestGpu, @"RTX\s*(\d)\d{3}", RegexOptions.IgnoreCase);
        if (m.Success && int.TryParse(m.Groups[1].Value, out int gen))
            rtxSeries = gen * 10; // e.g. 20, 30, 40, 50

        return new PcSpecs(cpu, Environment.ProcessorCount, ramGb, bestGpu, vendor, bestVramGb, rtxSeries);
    }
}

public sealed record SettingDef(string Key, string Label, string Group, string[] Choices);

public static class OptionsCatalog
{
    private static readonly string[] Quality = { "low", "medium", "high", "ultra" };
    private static readonly string[] Switch = { "off", "on" };

    public static readonly SettingDef[] All =
    {
        // Picture & Upscaling (F10 Picture)
        new("resolution", "Resolution", "Picture & DLSS / FSR / XeSS", new[] { "default", "1280x720", "1280x800", "1664x936", "1680x1050", "1920x1080", "1920x1200", "2560x1440", "2560x1600", "3840x2160", "3840x2400" }),
        new("frame_rate", "Frame-Rate Cap", "Picture & DLSS / FSR / XeSS", new[] { "default", "30", "40", "60" }),
        new("stream_budget", "Stream Budget (MB)", "Picture & DLSS / FSR / XeSS", new[] { "default", "2000", "2500", "3000", "3500" }),
        new("upscaler", "Upscaler", "Picture & DLSS / FSR / XeSS", new[] { "default", "off", "dlss", "fsr", "xess" }),
        new("upscaler_mode", "Upscaler Mode (incl. DLAA)", "Picture & DLSS / FSR / XeSS", new[] { "default", "native", "ultra quality", "quality", "balanced", "performance", "ultra performance" }),
        new("upscaler_sharpening", "Upscaler Sharpening", "Picture & DLSS / FSR / XeSS", new[] { "default", "off", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1" }),
        new("frame_generation", "Frame Generation", "Picture & DLSS / FSR / XeSS", new[] { "default", "off", "2x", "3x", "4x" }),
        new("frame_generator", "Frame Generator", "Picture & DLSS / FSR / XeSS", new[] { "default", "dlss", "fsr", "xess" }),
        new("ray_reconstruction", "DLSS Ray Reconstruction", "Picture & DLSS / FSR / XeSS", new[] { "default", "off", "on" }),
        new("reflex", "NVIDIA Reflex", "Picture & DLSS / FSR / XeSS", new[] { "default", "off", "on", "boost" }),
        new("texture_detail", "Texture Detail (Mip Drop)", "Picture & DLSS / FSR / XeSS", new[] { "default", "full", "1 level down", "2 levels down" }),
        new("scaling_mode", "Title Render Scale", "Picture & DLSS / FSR / XeSS", new[] { "default", "1/1", "1/2", "2/3", "3/4", "4/5", "5/6", "7/8", "9/10" }),
        new("taa", "Temporal Anti-Aliasing", "Picture & DLSS / FSR / XeSS", new[] { "default", "0", "1", "2" }),
        new("motion_blur", "Motion Blur", "Picture & DLSS / FSR / XeSS", new[] { "default", "off", "on" }),
        new("first_person", "First-Person Mode", "Picture & DLSS / FSR / XeSS", new[] { "default", "off", "on" }),
        new("sync_interval", "V-Sync Interval", "Picture & DLSS / FSR / XeSS", new[] { "default", "1", "2", "3", "4" }),
        new("gamma", "Gamma", "Picture & DLSS / FSR / XeSS", new[] { "default", "10", "12", "14", "15", "16", "18", "20", "22" }),

        // Quality & Tester (F10 Graphics / Tester)
        new("graphics_quality_preset", "Graphics Quality Preset", "Quality & Tester (F10)", new[] { "0", "1", "2", "3" }),
        new("texture_quality", "Texture Quality", "Quality & Tester (F10)", Quality),
        new("directional_shadow_quality", "Sun Shadow Quality", "Quality & Tester (F10)", Quality),
        new("local_shadow_quality", "Local Shadow Quality", "Quality & Tester (F10)", Quality),
        new("global_illumination_quality", "Global Illumination", "Quality & Tester (F10)", Quality),
        new("lighting_quality", "Lighting Quality", "Quality & Tester (F10)", Quality),
        new("reflection_quality", "Reflection Quality", "Quality & Tester (F10)", Quality),
        new("volumetrics_quality", "Volumetrics Quality", "Quality & Tester (F10)", Quality),
        new("water_quality", "Water Quality", "Quality & Tester (F10)", Quality),
        new("particle_quality", "Particle Quality", "Quality & Tester (F10)", Quality),
        new("tessellation", "Tessellation", "Quality & Tester (F10)", Quality),
        new("subsurface_scatter_quality", "Subsurface Scattering", "Quality & Tester (F10)", Quality),
        new("bvh_quality", "RT BVH Quality", "Quality & Tester (F10)", Quality),
        new("rt_directional_shadows", "RT Sun Shadows", "Quality & Tester (F10)", Quality),
        new("rt_local_shadows", "RT Local Shadows", "Quality & Tester (F10)", Quality),
        new("rt_lod_light_shadows", "RT Distant Lights", "Quality & Tester (F10)", Switch),
        new("rt_dynamic_shadows", "RT Moving Shadows", "Quality & Tester (F10)", Switch),
        new("shadow_soft_shadows", "Soft Shadows", "Quality & Tester (F10)", Quality),
        new("grass_lod", "Grass Detail Distance", "Quality & Tester (F10)", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2" }),
        new("lod_scale", "Object Detail Distance", "Quality & Tester (F10)", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2" }),
        new("vehicle_hd_count", "High-Detail Vehicles", "Quality & Tester (F10)", new[] { "0", "1", "2", "3", "4", "6", "8" }),
        new("async_compute_enabled", "Async Compute", "Quality & Tester (F10)", Switch),
        new("transfer_queues_enabled", "Transfer Queues", "Quality & Tester (F10)", Switch),
        new("vrs_enabled", "Variable-Rate Shading", "Quality & Tester (F10)", Switch)
    };

    public static Dictionary<string, string> GetDefaultOptions() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["resolution"] = "1920x1080",
        ["frame_rate"] = "30",
        ["stream_budget"] = "default",
        ["upscaler"] = "off",
        ["upscaler_mode"] = "quality",
        ["upscaler_sharpening"] = "off",
        ["frame_generation"] = "off",
        ["frame_generator"] = "dlss",
        ["reflex"] = "off",
        ["texture_detail"] = "full",
        ["scaling_mode"] = "2/3",
        ["taa"] = "1",
        ["motion_blur"] = "on",
        ["sync_interval"] = "1",
        ["gamma"] = "15",
        ["graphics_quality_preset"] = "2",
        ["texture_quality"] = "high",
        ["directional_shadow_quality"] = "high",
        ["local_shadow_quality"] = "high",
        ["global_illumination_quality"] = "high",
        ["lighting_quality"] = "high",
        ["reflection_quality"] = "high",
        ["volumetrics_quality"] = "high",
        ["water_quality"] = "high",
        ["particle_quality"] = "high",
        ["tessellation"] = "high",
        ["subsurface_scatter_quality"] = "high",
        ["bvh_quality"] = "medium",
        ["rt_directional_shadows"] = "medium",
        ["rt_local_shadows"] = "medium",
        ["rt_lod_light_shadows"] = "off",
        ["rt_dynamic_shadows"] = "off",
        ["shadow_soft_shadows"] = "high",
        ["grass_lod"] = "1",
        ["lod_scale"] = "1",
        ["vehicle_hd_count"] = "4",
        ["async_compute_enabled"] = "on",
        ["transfer_queues_enabled"] = "on",
        ["vrs_enabled"] = "off"
    };

    public static Dictionary<string, string> GetOptimizedOptions(PcSpecs specs)
    {
        bool isNvidia = specs.GpuVendor == "NVIDIA";
        bool isAmd = specs.GpuVendor == "AMD";
        bool lowVram = specs.VramGb > 0 && specs.VramGb < 6.5;
        bool midVram = specs.VramGb >= 6.5 && specs.VramGb < 10.5;
        bool highVram = specs.VramGb >= 10.5;

        string res = lowVram ? "1280x720" : "1920x1080";
        string budget = specs.RamGb <= 12 || lowVram ? "2000" : midVram ? "2000" : highVram && specs.RamGb >= 24 ? "3000" : "2500";
        string texDrop = lowVram || midVram ? "2 levels down" : "full";
        string upscaler = isNvidia ? "dlss" : "fsr";
        string upscalerMode = lowVram || midVram ? "performance" : "quality";
        string fg = isNvidia && specs.RtxSeries >= 20 ? "2x" : isAmd ? "2x" : "off";
        string fgGen = isNvidia && specs.RtxSeries >= 20 ? "dlss" : "fsr";
        string qualityMain = lowVram ? "low" : midVram ? "medium" : "high";

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["resolution"] = res,
            ["frame_rate"] = lowVram ? "30" : "60",
            ["stream_budget"] = budget,
            ["upscaler"] = upscaler,
            ["upscaler_mode"] = upscalerMode,
            ["upscaler_sharpening"] = "0.5",
            ["frame_generation"] = fg,
            ["frame_generator"] = fgGen,
            ["reflex"] = isNvidia ? "boost" : "off",
            ["texture_detail"] = texDrop,
            ["scaling_mode"] = "2/3",
            ["taa"] = "1",
            ["motion_blur"] = "off",
            ["sync_interval"] = "1",
            ["gamma"] = "15",
            ["graphics_quality_preset"] = lowVram ? "0" : midVram ? "1" : "2",
            ["texture_quality"] = qualityMain,
            ["directional_shadow_quality"] = qualityMain,
            ["local_shadow_quality"] = "low",
            ["global_illumination_quality"] = qualityMain,
            ["lighting_quality"] = qualityMain,
            ["reflection_quality"] = qualityMain,
            ["volumetrics_quality"] = "low",
            ["water_quality"] = qualityMain,
            ["particle_quality"] = "low",
            ["tessellation"] = qualityMain,
            ["subsurface_scatter_quality"] = "low",
            ["bvh_quality"] = "low",
            ["rt_directional_shadows"] = "low",
            ["rt_local_shadows"] = "low",
            ["rt_lod_light_shadows"] = "off",
            ["rt_dynamic_shadows"] = "off",
            ["shadow_soft_shadows"] = "low",
            ["grass_lod"] = lowVram ? "0.5" : "0.75",
            ["lod_scale"] = lowVram ? "0.75" : "1",
            ["vehicle_hd_count"] = lowVram ? "2" : "4",
            ["async_compute_enabled"] = "on",
            ["transfer_queues_enabled"] = "on",
            ["vrs_enabled"] = "on"
        };
    }

    public static List<SettingDef> GetDynamicSettings(string settingsIniPath)
    {
        var result = All.Select(s => new SettingDef(s.Key, s.Label, s.Group, s.Choices.ToArray())).ToList();
        var byKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < result.Count; i++) byKey[result[i].Key] = i;

        if (!File.Exists(settingsIniPath)) return result;

        string section = "Picture & DLSS / FSR / XeSS";
        string? pendingLabel = null;
        string[]? pendingChoices = null;

        foreach (var raw in File.ReadAllLines(settingsIniPath))
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line))
            {
                pendingLabel = null;
                pendingChoices = null;
                continue;
            }
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                var sec = line[1..^1].Trim();
                section = sec.Equals("picture", StringComparison.OrdinalIgnoreCase)
                    ? "Picture & DLSS / FSR / XeSS"
                    : "Quality & Tester (F10)";
                pendingLabel = null;
                pendingChoices = null;
                continue;
            }
            if (line.StartsWith(';') || line.StartsWith('#'))
            {
                var c = line.TrimStart(';', '#', ' ');
                var vm = Regex.Match(c, @"^Values:\s*([^\.]+)", RegexOptions.IgnoreCase);
                if (vm.Success)
                {
                    var parts = vm.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => x.Trim())
                        .Where(x => !string.IsNullOrEmpty(x) && !x.Contains(" to ", StringComparison.OrdinalIgnoreCase))
                        .ToArray();
                    if (parts.Length >= 2) pendingChoices = parts;
                }
                else if (pendingLabel == null && c.Contains('.'))
                {
                    var lbl = c[..c.IndexOf('.')].Trim();
                    if (lbl.Length is >= 2 and <= 42) pendingLabel = lbl;
                }
                continue;
            }

            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim();

            if (byKey.TryGetValue(key, out int existingIdx))
            {
                var cur = result[existingIdx];
                var merged = new List<string>(cur.Choices);
                if (pendingChoices != null)
                {
                    foreach (var ch in pendingChoices)
                        if (!merged.Contains(ch, StringComparer.OrdinalIgnoreCase)) merged.Add(ch);
                }
                if (!string.IsNullOrEmpty(val) && !merged.Contains(val, StringComparer.OrdinalIgnoreCase))
                    merged.Add(val);
                result[existingIdx] = cur with { Choices = merged.ToArray() };
            }
            else
            {
                var label = pendingLabel ?? System.Globalization.CultureInfo.InvariantCulture.TextInfo
                    .ToTitleCase(key.Replace('_', ' '));
                var choices = pendingChoices != null ? pendingChoices.ToList() : new List<string> { "default", "off", "on" };
                if (!string.IsNullOrEmpty(val) && !choices.Contains(val, StringComparer.OrdinalIgnoreCase))
                    choices.Add(val);
                byKey[key] = result.Count;
                result.Add(new SettingDef(key, label, section, choices.ToArray()));
            }
            pendingLabel = null;
            pendingChoices = null;
        }

        return result;
    }

    public static Dictionary<string, string> ReadIni(string path)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return dict;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#') || line.StartsWith(';')) continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var k = line[..eq].Trim();
            var v = line[(eq + 1)..].Trim();
            dict[k] = v;
        }
        return dict;
    }

    public static void WriteIni(string path, Dictionary<string, string> values)
    {
        var sb = new StringBuilder();
        foreach (var kv in values)
        {
            if (string.IsNullOrWhiteSpace(kv.Value) || kv.Value == "default") continue;
            sb.AppendLine($"{kv.Key} = {kv.Value}");
        }
        File.WriteAllText(path, sb.ToString());
    }

    public static void WriteSettingsIni(string path, Dictionary<string, string> values)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path))
        {
            var sb = new StringBuilder();
            foreach (var kv in values)
                sb.AppendLine($"{kv.Key} = {kv.Value}");
            File.WriteAllText(path, sb.ToString());
            return;
        }

        var lines = File.ReadAllLines(path).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(';') || trimmed.StartsWith('#') || trimmed.StartsWith('['))
                continue;
            int eq = trimmed.IndexOf('=');
            if (eq <= 0) continue;
            var k = trimmed[..eq].Trim();
            if (values.TryGetValue(k, out var newVal))
            {
                lines[i] = $"{k} = {newVal}";
                seen.Add(k);
            }
        }
        foreach (var kv in values)
        {
            if (!seen.Contains(kv.Key))
                lines.Add($"{kv.Key} = {kv.Value}");
        }
        File.WriteAllLines(path, lines);
    }
}

public static class WatchAnalyzer
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static async Task<string> AnalyzeAsync(PcSpecs specs)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"PC SPECS: {specs.Summary}");
        sb.AppendLine();

        var bwScores = new Dictionary<string, (int Rank, int Pct, string Status)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var bwHtml = await Http.GetStringAsync("https://buildwatch.online/");
            var plain = Regex.Replace(bwHtml, "<[^>]+>", " ");
            plain = Regex.Replace(plain, @"\s+", " ");
            foreach (Match m in Regex.Matches(plain, @"#(\d+)\s+([A-Za-z0-9\-_. ]+?)\s+·\s+(\d+)%\s+·\s+(\w+)"))
            {
                var name = m.Groups[2].Value.Trim();
                if (!bwScores.ContainsKey(name)
                    && int.TryParse(m.Groups[1].Value, out int rank)
                    && int.TryParse(m.Groups[3].Value, out int pct))
                {
                    bwScores[name] = (rank, pct, m.Groups[4].Value.Trim());
                }
            }
            sb.AppendLine($"[BuildWatch.online LIVE] Parsed {bwScores.Count} ranked builds:");
            foreach (var kv in bwScores.OrderBy(x => x.Value.Rank).Take(10))
                sb.AppendLine($"  #{kv.Value.Rank,-2} {kv.Key,-22} {kv.Value.Pct}% ({kv.Value.Status})");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"[BuildWatch.online] Offline or unreachable ({ex.Message}). Using cached baseline:");
            sb.AppendLine("  #1 GIMZZY 94% · #2 CNF 92% · #3 VIctory-xmem 84% · #6 mandy (DMCA'd) 79% · #7 foxhound 77%");
        }

        sb.AppendLine();
        try
        {
            var pwJson = await Http.GetStringAsync("https://portwatch-vi.xyz/data/tracker.json");
            using var doc = JsonDocument.Parse(pwJson);
            if (doc.RootElement.TryGetProperty("efforts", out var efforts))
            {
                sb.AppendLine("[PortWatch-VI.xyz LIVE] Bundled & Top Build Notes:");
                foreach (var e in efforts.EnumerateArray())
                {
                    var name = e.TryGetProperty("name", out var np) ? np.GetString() ?? "" : "";
                    if (string.IsNullOrEmpty(name)) continue;
                    if (name.Contains("CNF", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("VIctory-NVIDIA", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("Foxhound", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("Belobug", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("Kelvaroq", StringComparison.OrdinalIgnoreCase))
                    {
                        var gpu = e.TryGetProperty("gpu", out var gp) && gp.ValueKind == JsonValueKind.Array
                            ? string.Join("/", gp.EnumerateArray().Select(x => x.GetString()))
                            : "Any";
                        var sum = e.TryGetProperty("summary", out var sp) ? sp.GetString() ?? "" : "";
                        if (sum.Length > 150) sum = sum[..150] + "...";
                        sb.AppendLine($"  • {name} [{gpu}]: {sum}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"[PortWatch-VI.xyz] Offline or unreachable ({ex.Message}).");
        }

        sb.AppendLine();
        sb.AppendLine("RECOMMENDATION FOR YOUR PC:");
        string bestBuild;
        string why;
        if (specs.GpuVendor == "NVIDIA")
        {
            bestBuild = "Vodka (v0.5.4)";
            why = specs.RtxSeries >= 40
                ? $"Your {specs.GpuName} supports DLSS 3 + Frame Generation + Reflex. Vodka (v0.5.4) is the #1 Main Build (+27% city CPU speedup & 8 GB VRAM DLSS FG hotfix). Alternative: SecretWars (LarpCity v1.3.1-rc.4)."
                : $"Your {specs.GpuName} ({specs.VramGb:F1} GB VRAM) works best with Vodka (v0.5.4) using DLSS + 8 GB VRAM FG fix. Alternative: SecretWars (LarpCity v1.3.1-rc.4).";
        }
        else if (specs.GpuVendor == "AMD")
        {
            bestBuild = "SecretWars (LarpCity 1.3.1)";
            why = $"Your {specs.GpuName} can run SecretWars (LarpCity v1.3.1-rc.4) with FSR + Frame Gen or Vodka (v0.5.4).";
        }
        else
        {
            bestBuild = "Vodka (v0.5.4)";
            why = "Vodka (v0.5.4) gives the best CPU speedup and memory guard; use 720p + FSR Performance if VRAM is limited.";
        }
        sb.AppendLine($"  ★ Best Suitable Build: {bestBuild}");
        sb.AppendLine($"  {why}");
        return sb.ToString();
    }
}

public sealed class BuildVersionsState
{
    public string VodkaVersion { get; set; } = "v0.6.1";
    public string SecretWarsVersion { get; set; } = "v1.3.1-rc.4";
    public string LmbVersion { get; set; } = "v0.8.1";
}

public static class BuildUpdater
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("SecretWarsLauncher/1.0");
        return c;
    }

    public static BuildVersionsState LoadVersions(string root)
    {
        var p = Path.Combine(root, "build-versions.json");
        try
        {
            if (File.Exists(p))
                return JsonSerializer.Deserialize<BuildVersionsState>(File.ReadAllText(p)) ?? new BuildVersionsState();
        }
        catch { }
        return new BuildVersionsState();
    }

    public static void SaveVersions(string root, BuildVersionsState state)
    {
        try
        {
            File.WriteAllText(Path.Combine(root, "build-versions.json"),
                JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static async Task<(bool HasUpdate, string Message)> CheckOnlyAsync(string root)
    {
        var state = LoadVersions(root);
        var updates = new List<string>();
        try
        {
            var json = await Http.GetStringAsync("https://api.github.com/repos/skuza-oss/vodka/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var latest = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!string.IsNullOrWhiteSpace(latest) && !string.Equals(latest, state.VodkaVersion, StringComparison.OrdinalIgnoreCase))
                updates.Add($"Vodka {latest}");
        }
        catch { }

        try
        {
            var json = await Http.GetStringAsync("https://git.larpcity.xyz/api/v1/repos/larpcity/larp/releases?limit=15");
            using var doc = JsonDocument.Parse(json);
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                var tag = rel.GetProperty("tag_name").GetString() ?? "";
                if (tag.Contains("linux", StringComparison.OrdinalIgnoreCase)
                    || tag.Contains("arc", StringComparison.OrdinalIgnoreCase)
                    || tag.Contains("amd", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.IsNullOrWhiteSpace(tag) && !string.Equals(tag, state.SecretWarsVersion, StringComparison.OrdinalIgnoreCase))
                    updates.Add($"SecretWars {tag}");
                break;
            }
        }
        catch { }

        try
        {
            var json = await Http.GetStringAsync("https://api.github.com/repos/larp-more-better/larp-more-better/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var latest = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!string.IsNullOrWhiteSpace(latest) && !string.Equals(latest, state.LmbVersion, StringComparison.OrdinalIgnoreCase))
                updates.Add($"larp-more-better {latest}");
        }
        catch { }

        return updates.Count > 0
            ? (true, "Update: " + string.Join(" · ", updates))
            : (false, "");
    }

    public static async Task<string> CheckAndUpdateAsync(string root, string binDir, Action<string> onProgress)
    {
        var state = LoadVersions(root);
        var notes = new List<string>();
        bool anyUpdated = false;

        // 1. Check skuza-oss/vodka latest
        try
        {
            onProgress("Checking Vodka updates...");
            var json = await Http.GetStringAsync("https://api.github.com/repos/skuza-oss/vodka/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var latestTag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!string.IsNullOrWhiteSpace(latestTag) && !string.Equals(latestTag, state.VodkaVersion, StringComparison.OrdinalIgnoreCase))
            {
                string? zipUrl = null;
                foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
                {
                    var name = a.GetProperty("name").GetString() ?? "";
                    if (name.Equals("vodka-win64.zip", StringComparison.OrdinalIgnoreCase))
                    {
                        zipUrl = a.GetProperty("browser_download_url").GetString();
                        break;
                    }
                }
                if (!string.IsNullOrEmpty(zipUrl))
                {
                    onProgress($"Downloading Vodka {latestTag}...");
                    var tmpZip = Path.Combine(Path.GetTempPath(), "sw-vodka-" + Guid.NewGuid().ToString("N")[..8] + ".zip");
                    var tmpExt = Path.Combine(Path.GetTempPath(), "sw-vodka-ext-" + Guid.NewGuid().ToString("N")[..8]);
                    try
                    {
                        var bytes = await Http.GetByteArrayAsync(zipUrl);
                        await File.WriteAllBytesAsync(tmpZip, bytes);
                        System.IO.Compression.ZipFile.ExtractToDirectory(tmpZip, tmpExt, true);

                        var vd = Path.Combine(binDir, "vodka");
                        Directory.CreateDirectory(vd);
                        foreach (var f in new[] { "vodka.exe", "README.md", "CHANGELOG.md", "LICENSE" })
                        {
                            var srcF = Path.Combine(tmpExt, f);
                            if (File.Exists(srcF)) File.Copy(srcF, Path.Combine(vd, f), true);
                        }
                        foreach (var d in new[] { "shader-replace", "licenses", "scripts" })
                        {
                            var srcD = Path.Combine(tmpExt, d);
                            var dstD = Path.Combine(vd, d);
                            if (Directory.Exists(srcD))
                            {
                                if (Directory.Exists(dstD)) Directory.Delete(dstD, true);
                                CopyDir(srcD, dstD);
                            }
                        }
                        notes.Add($"Updated Vodka: {state.VodkaVersion} -> {latestTag} (cache & saves preserved)");
                        state.VodkaVersion = latestTag;
                        anyUpdated = true;
                    }
                    finally
                    {
                        try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
                        try { if (Directory.Exists(tmpExt)) Directory.Delete(tmpExt, true); } catch { }
                    }
                }
            }
            else
            {
                notes.Add($"Vodka is up to date ({state.VodkaVersion})");
            }
        }
        catch (Exception ex)
        {
            notes.Add($"Vodka check failed: {ex.Message}");
        }

        // 2. Check larpcity/larp latest Windows NVIDIA release
        try
        {
            onProgress("Checking SecretWars (LarpCity) updates...");
            var json = await Http.GetStringAsync("https://git.larpcity.xyz/api/v1/repos/larpcity/larp/releases?limit=15");
            using var doc = JsonDocument.Parse(json);
            JsonElement? match = null;
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                var tag = rel.GetProperty("tag_name").GetString() ?? "";
                if (tag.Contains("linux", StringComparison.OrdinalIgnoreCase)
                    || tag.Contains("arc", StringComparison.OrdinalIgnoreCase)
                    || tag.Contains("amd", StringComparison.OrdinalIgnoreCase))
                    continue;
                match = rel;
                break;
            }
            if (match.HasValue)
            {
                var latestTag = match.Value.GetProperty("tag_name").GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(latestTag) && !string.Equals(latestTag, state.SecretWarsVersion, StringComparison.OrdinalIgnoreCase))
                {
                    string? zipUrl = null;
                    foreach (var a in match.Value.GetProperty("assets").EnumerateArray())
                    {
                        var name = a.GetProperty("name").GetString() ?? "";
                        if (name.EndsWith("-UPDATE.zip", StringComparison.OrdinalIgnoreCase))
                        {
                            zipUrl = a.GetProperty("browser_download_url").GetString();
                            break;
                        }
                        if (zipUrl == null && name.EndsWith("-FULL.zip", StringComparison.OrdinalIgnoreCase))
                            zipUrl = a.GetProperty("browser_download_url").GetString();
                    }
                    if (!string.IsNullOrEmpty(zipUrl))
                    {
                        onProgress($"Downloading SecretWars {latestTag}...");
                        var tmpZip = Path.Combine(Path.GetTempPath(), "sw-larp-" + Guid.NewGuid().ToString("N")[..8] + ".zip");
                        var tmpExt = Path.Combine(Path.GetTempPath(), "sw-larp-ext-" + Guid.NewGuid().ToString("N")[..8]);
                        try
                        {
                            var bytes = await Http.GetByteArrayAsync(zipUrl);
                            await File.WriteAllBytesAsync(tmpZip, bytes);
                            System.IO.Compression.ZipFile.ExtractToDirectory(tmpZip, tmpExt, true);

                            var larpRoot = Directory.Exists(Path.Combine(tmpExt, "Larp", "bin"))
                                ? Path.Combine(tmpExt, "Larp")
                                : tmpExt;
                            var srcBin = Path.Combine(larpRoot, "bin");
                            var srcExe = Path.Combine(srcBin, "larp.exe");
                            if (File.Exists(srcExe))
                                File.Copy(srcExe, Path.Combine(binDir, "secretwars.exe"), true);
                            foreach (var d in new[] { "shader-replace", "D3D12", "dlss", "fsr" })
                            {
                                var sd = Path.Combine(srcBin, d);
                                if (Directory.Exists(sd))
                                {
                                    var dd = Path.Combine(binDir, d);
                                    if (Directory.Exists(dd)) Directory.Delete(dd, true);
                                    CopyDir(sd, dd);
                                }
                            }
                            notes.Add($"Updated SecretWars: {state.SecretWarsVersion} -> {latestTag} (cache & saves preserved)");
                            state.SecretWarsVersion = latestTag;
                            anyUpdated = true;
                        }
                        finally
                        {
                            try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
                            try { if (Directory.Exists(tmpExt)) Directory.Delete(tmpExt, true); } catch { }
                        }
                    }
                }
                else
                {
                    notes.Add($"SecretWars is up to date ({state.SecretWarsVersion})");
                }
            }
        }
        catch (Exception ex)
        {
            notes.Add($"SecretWars check failed: {ex.Message}");
        }

        // 3. Check larp-more-better/larp-more-better latest
        try
        {
            onProgress("Checking larp-more-better updates...");
            var json = await Http.GetStringAsync("https://api.github.com/repos/larp-more-better/larp-more-better/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var latestTag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!string.IsNullOrWhiteSpace(latestTag) && !string.Equals(latestTag, state.LmbVersion, StringComparison.OrdinalIgnoreCase))
            {
                string? zipUrl = null;
                foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
                {
                    var name = a.GetProperty("name").GetString() ?? "";
                    if (name.StartsWith("LarpMoreBetter-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        if (name.Contains("dropin", StringComparison.OrdinalIgnoreCase)) { zipUrl = a.GetProperty("browser_download_url").GetString(); break; }
                        zipUrl ??= a.GetProperty("browser_download_url").GetString();
                    }
                }
                if (!string.IsNullOrEmpty(zipUrl))
                {
                    onProgress($"Downloading larp-more-better {latestTag}...");
                    var tmpZip = Path.Combine(Path.GetTempPath(), "sw-lmb-" + Guid.NewGuid().ToString("N")[..8] + ".zip");
                    var tmpExt = Path.Combine(Path.GetTempPath(), "sw-lmb-ext-" + Guid.NewGuid().ToString("N")[..8]);
                    try
                    {
                        var bytes = await Http.GetByteArrayAsync(zipUrl);
                        await File.WriteAllBytesAsync(tmpZip, bytes);
                        System.IO.Compression.ZipFile.ExtractToDirectory(tmpZip, tmpExt, true);

                        var ld = Path.Combine(binDir, "lmb");
                        Directory.CreateDirectory(ld);
                        var inner = Directory.GetDirectories(tmpExt).FirstOrDefault(d => Directory.Exists(Path.Combine(d, "bin"))) ?? tmpExt;
                        var srcBin = Directory.Exists(Path.Combine(inner, "bin")) ? Path.Combine(inner, "bin") : inner;

                        foreach (var f in new[] { "larp.exe", "BUILD.txt", "version.json", "SHA256SUMS.txt" })
                        {
                            var sf = Path.Combine(srcBin, f);
                            if (File.Exists(sf)) File.Copy(sf, Path.Combine(ld, f), true);
                        }
                        if (File.Exists(Path.Combine(inner, "README.txt")))
                            File.Copy(Path.Combine(inner, "README.txt"), Path.Combine(ld, "README.txt"), true);

                        foreach (var d in new[] { "D3D12", "shader-replace", "presets", "legal", "xess", "streamline" })
                        {
                            var sd = Path.Combine(srcBin, d);
                            if (Directory.Exists(sd)) CopyDir(sd, Path.Combine(ld, d));
                        }
                        notes.Add($"Updated larp-more-better: {state.LmbVersion} -> {latestTag} (cache & saves preserved)");
                        state.LmbVersion = latestTag;
                        anyUpdated = true;
                    }
                    finally
                    {
                        try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
                        try { if (Directory.Exists(tmpExt)) Directory.Delete(tmpExt, true); } catch { }
                    }
                }
            }
            else
            {
                notes.Add($"larp-more-better is up to date ({state.LmbVersion})");
            }
        }
        catch (Exception ex)
        {
            notes.Add($"larp-more-better check failed: {ex.Message}");
        }

        if (anyUpdated) SaveVersions(root, state);
        return string.Join("\n• ", notes);
    }

    private static void CopyDir(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src))
            File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(src))
            CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
    }
}
