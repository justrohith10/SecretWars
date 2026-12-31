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

    public static Dictionary<string, string> GetDefaultOptions()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in All) d[s.Key] = "default";
        return d;
    }

    public static Dictionary<string, string> GetQualityPreset(string tier)
    {
        bool low = tier.Equals("low", StringComparison.OrdinalIgnoreCase);
        bool high = tier.Equals("high", StringComparison.OrdinalIgnoreCase);
        string q = low ? "low" : high ? "high" : "medium";
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["resolution"] = low ? "1280x720" : high ? "1920x1080" : "1664x936",
            ["frame_rate"] = "60",
            ["stream_budget"] = low ? "2000" : high ? "2500" : "2200",
            ["upscaler"] = "default",
            ["upscaler_mode"] = "default",
            ["upscaler_sharpening"] = "default",
            ["frame_generation"] = "default",
            ["frame_generator"] = "default",
            ["reflex"] = "default",
            ["texture_detail"] = low ? "1 level down" : "full",
            ["scaling_mode"] = "2/3",
            ["taa"] = "1",
            ["motion_blur"] = low ? "off" : "default",
            ["sync_interval"] = "default",
            ["gamma"] = "15",
            ["graphics_quality_preset"] = low ? "0" : high ? "2" : "1",
            ["texture_quality"] = q,
            ["directional_shadow_quality"] = q,
            ["local_shadow_quality"] = q,
            ["global_illumination_quality"] = q,
            ["lighting_quality"] = q,
            ["reflection_quality"] = q,
            ["volumetrics_quality"] = q,
            ["water_quality"] = q,
            ["particle_quality"] = q,
            ["tessellation"] = q,
            ["subsurface_scatter_quality"] = q,
            ["bvh_quality"] = low ? "low" : "medium",
            ["rt_directional_shadows"] = low ? "low" : "medium",
            ["rt_local_shadows"] = low ? "low" : "medium",
            ["rt_lod_light_shadows"] = "off",
            ["rt_dynamic_shadows"] = "off",
            ["shadow_soft_shadows"] = q,
            ["grass_lod"] = low ? "0.5" : high ? "1" : "0.75",
            ["lod_scale"] = low ? "0.75" : "1",
            ["vehicle_hd_count"] = low ? "2" : "4",
            ["async_compute_enabled"] = "on",
            ["transfer_queues_enabled"] = "on",
            ["vrs_enabled"] = high ? "off" : "on"
        };
    }

    public static Dictionary<string, string> GetOptimizedOptions(PcSpecs specs)
    {
        bool isNvidia = specs.GpuVendor == "NVIDIA";
        bool isAmd = specs.GpuVendor == "AMD";
        bool lowVram = specs.VramGb > 0 && specs.VramGb < 6.5;
        bool midVram = specs.VramGb >= 6.5 && specs.VramGb < 10.5;
        bool highVram = specs.VramGb >= 10.5;

        // Sweet-spot per PC specs: keep hair, weapon, textures, shadows, GI & water at Medium/High
        // (never ugly Low on 8GB+ cards), while keeping RT light so base FPS stays 25+ for smooth FG.
        string res = lowVram ? "1280x720" : midVram ? "1664x936" : "1920x1080";
        string budget = specs.RamGb <= 12 || lowVram ? "2200" : midVram ? "3200" : highVram && specs.RamGb >= 24 ? "3977" : "3500";
        string q = lowVram ? "low" : midVram ? "medium" : "high";
        string texDetail = lowVram ? "2 levels down" : midVram ? "1 level down" : "full";
        string upscaler = isNvidia ? "dlss" : "fsr";
        string upscalerMode = lowVram ? "performance" : midVram ? "balanced" : "quality";
        string fg = isNvidia && specs.RtxSeries >= 40 ? "4x" : isNvidia && specs.RtxSeries >= 20 ? "2x" : isAmd ? "2x" : "off";
        string fgGen = isNvidia && specs.RtxSeries >= 20 ? "dlss" : "fsr";

        var opts = GetDefaultOptions();
        opts["resolution"] = res;
        opts["frame_rate"] = "60";
        opts["desired_fps"] = "60";
        opts["stream_budget"] = budget;
        opts["upscaler"] = upscaler;
        opts["upscaler_mode"] = upscalerMode;
        opts["upscaler_sharpening"] = "0.3";
        opts["frame_generation"] = fg;
        opts["frame_generator"] = fgGen;
        opts["reflex"] = isNvidia ? "boost" : "off";
        opts["texture_detail"] = texDetail;
        opts["motion_blur"] = "off";
        opts["sync_interval"] = "default";
        opts["graphics_quality_preset"] = lowVram ? "0" : midVram ? "1" : "2";
        opts["texture_quality"] = q;
        opts["ped_max_texture_quality"] = q;
        opts["ped_prop_max_texture_quality"] = q;
        opts["weapon_max_texture_quality"] = q;
        opts["hair_gpu_memory_budget"] = q;
        opts["hair_simulation_quality"] = q;
        opts["directional_shadow_quality"] = q;
        opts["local_shadow_quality"] = q;
        opts["shadow_soft_shadows"] = q;
        opts["global_illumination_quality"] = q;
        opts["lighting_quality"] = q;
        opts["reflection_quality"] = q;
        opts["volumetrics_quality"] = q;
        opts["water_quality"] = q;
        opts["particle_quality"] = q;
        opts["tessellation"] = q;
        opts["subsurface_scatter_quality"] = q;
        opts["bvh_quality"] = highVram ? "medium" : "low";
        opts["rt_directional_shadows"] = highVram ? "medium" : "low";
        opts["rt_local_shadows"] = highVram ? "medium" : "off";
        opts["rt_lod_light_shadows"] = "off";
        opts["rt_dynamic_shadows"] = "off";
        opts["grass_lod"] = lowVram ? "0.5" : midVram ? "0.75" : "1";
        opts["lod_scale"] = lowVram ? "0.75" : "1";
        opts["vehicle_hd_count"] = lowVram ? "2" : "4";
        opts["async_compute_enabled"] = "on";
        opts["transfer_queues_enabled"] = "on";
        opts["vrs_enabled"] = highVram ? "off" : "on";
        return opts;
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
            bestBuild = "Vodka Continued (1.1.2)";
            why = specs.RtxSeries >= 40
                ? $"Your {specs.GpuName} supports DLSS 3 + Frame Gen + Reflex. Vodka Continued (1.1.2) is the #1 Main Build with MFG-Unlocker 1.8.1 and CPU optimizations. Alternative: VIctory Suspect (v2.4.0 · NVIDIA Edition)."
                : $"Your {specs.GpuName} ({specs.VramGb:F1} GB VRAM) works best with Vodka Continued (1.1.2) or VIctory Suspect (v2.4.0 · NVIDIA Edition).";
        }
        else if (specs.GpuVendor == "AMD")
        {
            bestBuild = "larp-more-better (v0.8.1)";
            why = $"Your {specs.GpuName} works great with larp-more-better (v0.8.1) (FSR/XeSS 3.0.2 + CAS) or Vodka Continued (1.1.2).";
        }
        else
        {
            bestBuild = "Vodka Continued (1.1.2)";
            why = "Vodka Continued (1.1.2) gives the best CPU speedup; use 720p + FSR Performance if VRAM is limited.";
        }
        sb.AppendLine($"  ★ Best Suitable Build: {bestBuild}");
        sb.AppendLine($"  {why}");
        return sb.ToString();
    }
}

public sealed class BuildVersionsState
{
    public string VodkaContinuedVersion { get; set; } = "vodka-continued-1.1.2";
    public string SuspectVersion { get; set; } = "v2.4.0";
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
            var json = await Http.GetStringAsync("https://codefloe.com/api/v1/repos/ClemEsBot1/vodka-continued/releases?limit=1");
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.GetArrayLength() > 0)
            {
                var latest = doc.RootElement[0].GetProperty("tag_name").GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(latest) && !string.Equals(latest, state.VodkaContinuedVersion, StringComparison.OrdinalIgnoreCase))
                    updates.Add($"Vodka Continued {latest}");
            }
        }
        catch { }

        try
        {
            var json = await Http.GetStringAsync("https://api.github.com/repos/DKSus17/Suspect/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var latest = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!string.IsNullOrWhiteSpace(latest) && !string.Equals(latest, state.SuspectVersion, StringComparison.OrdinalIgnoreCase))
                updates.Add($"VIctory Suspect {latest}");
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

        // 1. Check ClemEsBot1/vodka-continued latest (hosted on git.gtahub.st)
        try
        {
            onProgress("Checking Vodka Continued updates...");
            var json = await Http.GetStringAsync("https://codefloe.com/api/v1/repos/ClemEsBot1/vodka-continued/releases?limit=1");
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.GetArrayLength() > 0)
            {
                var latestTag = doc.RootElement[0].GetProperty("tag_name").GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(latestTag) && !string.Equals(latestTag, state.VodkaContinuedVersion, StringComparison.OrdinalIgnoreCase))
                {
                    var zipUrl = $"https://git.gtahub.st/ClemEsBot1/vodka-continued/releases/download/{latestTag}/vodka-continued-win64.zip";
                    onProgress($"Downloading Vodka Continued {latestTag}...");
                    var tmpZip = Path.Combine(Path.GetTempPath(), "sw-vc-" + Guid.NewGuid().ToString("N")[..8] + ".zip");
                    var tmpExt = Path.Combine(Path.GetTempPath(), "sw-vc-ext-" + Guid.NewGuid().ToString("N")[..8]);
                    try
                    {
                        var bytes = await Http.GetByteArrayAsync(zipUrl);
                        await File.WriteAllBytesAsync(tmpZip, bytes);
                        System.IO.Compression.ZipFile.ExtractToDirectory(tmpZip, tmpExt, true);

                        var vd = Path.Combine(binDir, "vodka-continued");
                        Directory.CreateDirectory(vd);
                        foreach (var f in new[] { "vodka-continued.exe", "README.md", "CHANGELOG.md", "LICENSE" })
                        {
                            var srcF = Path.Combine(tmpExt, f);
                            if (File.Exists(srcF)) File.Copy(srcF, Path.Combine(vd, f), true);
                        }
                        foreach (var d in new[] { "shader-replace", "licenses", "scripts", "native" })
                        {
                            var srcD = Path.Combine(tmpExt, d);
                            var dstD = Path.Combine(vd, d);
                            if (Directory.Exists(srcD))
                            {
                                if (Directory.Exists(dstD)) Directory.Delete(dstD, true);
                                CopyDir(srcD, dstD);
                            }
                        }
                        notes.Add($"Updated Vodka Continued: {state.VodkaContinuedVersion} -> {latestTag} (cache & saves preserved)");
                        state.VodkaContinuedVersion = latestTag;
                        anyUpdated = true;
                    }
                    finally
                    {
                        try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
                        try { if (Directory.Exists(tmpExt)) Directory.Delete(tmpExt, true); } catch { }
                    }
                }
                else
                {
                    notes.Add($"Vodka Continued is up to date ({state.VodkaContinuedVersion})");
                }
            }
        }
        catch (Exception ex)
        {
            notes.Add($"Vodka Continued check failed: {ex.Message}");
        }

        // 2. Check DKSus17/Suspect latest
        try
        {
            onProgress("Checking VIctory Suspect updates...");
            var json = await Http.GetStringAsync("https://api.github.com/repos/DKSus17/Suspect/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var latestTag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!string.IsNullOrWhiteSpace(latestTag) && !string.Equals(latestTag, state.SuspectVersion, StringComparison.OrdinalIgnoreCase))
            {
                string? zipUrl = null;
                foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
                {
                    var name = a.GetProperty("name").GetString() ?? "";
                    if (name.StartsWith("VIctory-Suspect-Engine-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        zipUrl = a.GetProperty("browser_download_url").GetString();
                        break;
                    }
                }
                if (!string.IsNullOrEmpty(zipUrl))
                {
                    onProgress($"Downloading VIctory Suspect {latestTag}...");
                    var tmpZip = Path.Combine(Path.GetTempPath(), "sw-sus-" + Guid.NewGuid().ToString("N")[..8] + ".zip");
                    var tmpExt = Path.Combine(Path.GetTempPath(), "sw-sus-ext-" + Guid.NewGuid().ToString("N")[..8]);
                    try
                    {
                        var bytes = await Http.GetByteArrayAsync(zipUrl);
                        await File.WriteAllBytesAsync(tmpZip, bytes);
                        System.IO.Compression.ZipFile.ExtractToDirectory(tmpZip, tmpExt, true);

                        var sd = Path.Combine(binDir, "suspect");
                        Directory.CreateDirectory(sd);
                        CopyDir(tmpExt, sd);
                        notes.Add($"Updated VIctory Suspect: {state.SuspectVersion} -> {latestTag} (cache & saves preserved)");
                        state.SuspectVersion = latestTag;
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
                notes.Add($"VIctory Suspect is up to date ({state.SuspectVersion})");
            }
        }
        catch (Exception ex)
        {
            notes.Add($"VIctory Suspect check failed: {ex.Message}");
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
