using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace DoomsdayLauncher;

public sealed class ModEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string SourcePath { get; set; } = "";
    public string Kind { get; set; } = ""; // ZIP Pack, ASI, DLL, VISE Package, Folder Pack
    public bool Enabled { get; set; }
    public bool Compatible { get; set; } = true;
    public string StatusText { get; set; } = "Ready";
    public List<string> Notes { get; set; } = new();
}

public sealed class ModsConfig
{
    public string ModsFolder { get; set; } = "";
    public Dictionary<string, bool> EnabledMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class ModsManager
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static ModsConfig LoadConfig(string root)
    {
        var cfgPath = Path.Combine(root, "mods-config.json");
        var defaultDir = Path.Combine(root, "mods");
        Directory.CreateDirectory(defaultDir);
        if (File.Exists(cfgPath))
        {
            try
            {
                var cfg = JsonSerializer.Deserialize<ModsConfig>(File.ReadAllText(cfgPath));
                if (cfg != null)
                {
                    if (string.IsNullOrWhiteSpace(cfg.ModsFolder) || !Directory.Exists(cfg.ModsFolder))
                        cfg.ModsFolder = defaultDir;
                    cfg.EnabledMap ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                    return cfg;
                }
            }
            catch { }
        }
        return new ModsConfig { ModsFolder = defaultDir };
    }

    public static void SaveConfig(string root, ModsConfig cfg)
    {
        var cfgPath = Path.Combine(root, "mods-config.json");
        File.WriteAllText(cfgPath, JsonSerializer.Serialize(cfg, JsonOpts));
    }

    public static List<ModEntry> ScanFolder(ModsConfig cfg)
    {
        var list = new List<ModEntry>();
        var folder = cfg.ModsFolder;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return list;

        // 1. Scan .zip, .7z, .rar mod packs
        foreach (var arcPath in Directory.GetFiles(folder, "*.*")
                     .Where(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                              || f.EndsWith(".7z", StringComparison.OrdinalIgnoreCase)
                              || f.EndsWith(".rar", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(Path.GetFileName))
        {
            var name = Path.GetFileName(arcPath);
            var entry = arcPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                ? InspectZipPack(arcPath, name)
                : InspectTarArchivePack(arcPath, name);
            entry.Enabled = entry.Compatible && cfg.EnabledMap.TryGetValue(entry.Id, out var en) && en;
            list.Add(entry);
        }

        // 2. Scan loose .dll / .asi mods
        foreach (var file in Directory.GetFiles(folder, "*.*")
                     .Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(Path.GetFileName))
        {
            var name = Path.GetFileName(file);
            var isAsi = file.EndsWith(".asi", StringComparison.OrdinalIgnoreCase);
            var entry = new ModEntry
            {
                Id = name,
                Name = name,
                SourcePath = file,
                Kind = isAsi ? "ASI Plugin" : "Native DLL"
            };
            var peCheck = CheckPe64(file);
            if (!peCheck.ok)
            {
                entry.Compatible = false;
                entry.StatusText = $"Incompatible: {peCheck.reason}";
            }
            else
            {
                entry.Compatible = true;
                entry.StatusText = "Compatible (x64)";
            }
            entry.Enabled = entry.Compatible && cfg.EnabledMap.TryGetValue(entry.Id, out var en) && en;
            list.Add(entry);
        }

        // 3. Scan subfolders (VISE packages or extracted mod folders)
        foreach (var dir in Directory.GetDirectories(folder).OrderBy(Path.GetFileName))
        {
            var name = Path.GetFileName(dir);
            if (name.StartsWith(".", StringComparison.Ordinal)) continue;
            var entry = InspectSubfolder(dir, name);
            entry.Enabled = entry.Compatible && cfg.EnabledMap.TryGetValue(entry.Id, out var en) && en;
            list.Add(entry);
        }

        // Dependency check: warn if enabled .asi files exist without ViceHook.dll
        bool hasViceHook = list.Any(m => m.Enabled && m.Compatible &&
            (m.Name.Contains("ViceHook", StringComparison.OrdinalIgnoreCase) ||
             m.Notes.Any(n => n.Equals("ViceHook.dll", StringComparison.OrdinalIgnoreCase))));
        foreach (var m in list)
        {
            if (m.Enabled && (m.Kind == "ASI Plugin" || m.Notes.Any(n => n.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))) && !hasViceHook)
            {
                m.StatusText = "Warning: Enable ViceHook.dll for .asi plugins";
            }
        }

        return list;
    }

    private static ModEntry InspectZipPack(string zipPath, string name)
    {
        var entry = new ModEntry { Id = name, Name = Path.GetFileNameWithoutExtension(name), SourcePath = zipPath, Kind = "ZIP Pack" };
        try
        {
            using var za = ZipFile.OpenRead(zipPath);
            var files = za.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
            bool hasVise = files.Any(e => e.Name.Equals("vise.mod.json", StringComparison.OrdinalIgnoreCase));
            var binaries = files.Where(e => e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)).ToList();
            var scripts = files.Where(e => e.Name.EndsWith(".luau", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).ToList();
            bool hasRpf = files.Any(e => e.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));

            if (hasVise) entry.Kind = "VISE ZIP Pack";
            if (binaries.Count == 0 && scripts.Count == 0 && !hasVise && !hasRpf)
            {
                entry.Compatible = false;
                entry.StatusText = "Incompatible: No .dll, .asi, .luau, .rpf, or vise.mod.json inside ZIP";
                return entry;
            }

            foreach (var b in binaries)
            {
                entry.Notes.Add(b.Name);
                using var s = b.Open();
                var pe = CheckPe64Stream(s);
                if (!pe.ok)
                {
                    entry.Compatible = false;
                    entry.StatusText = $"Incompatible ({b.Name}): {pe.reason}";
                    return entry;
                }
            }
            foreach (var sc in scripts) entry.Notes.Add(sc.Name);

            entry.Compatible = true;
            entry.StatusText = $"Compatible ({binaries.Count} DLL/ASI, {scripts.Count} scripts)";
        }
        catch (Exception ex)
        {
            entry.Compatible = false;
            entry.StatusText = $"Incompatible: Invalid ZIP ({ex.Message})";
        }
        return entry;
    }

    private static ModEntry InspectTarArchivePack(string archivePath, string name)
    {
        var ext = Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
        var entry = new ModEntry { Id = name, Name = Path.GetFileNameWithoutExtension(name), SourcePath = archivePath, Kind = $"{ext} Pack" };
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "tar.exe",
                Arguments = $"-tf \"{archivePath}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = System.Diagnostics.Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(15000);
            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                              .Where(l => !l.EndsWith("/", StringComparison.Ordinal) && !l.EndsWith("\\", StringComparison.Ordinal))
                              .ToList();
            if (lines.Count == 0)
            {
                entry.Compatible = false;
                entry.StatusText = $"Incompatible: Empty or unreadable {ext} archive";
                return entry;
            }
            bool hasVise = lines.Any(l => Path.GetFileName(l).Equals("vise.mod.json", StringComparison.OrdinalIgnoreCase));
            var binaries = lines.Where(l => l.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || l.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)).ToList();
            var scripts = lines.Where(l => l.EndsWith(".luau", StringComparison.OrdinalIgnoreCase) || l.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).ToList();
            bool hasRpf = lines.Any(l => l.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));

            if (hasVise) entry.Kind = $"VISE {ext} Pack";
            if (binaries.Count == 0 && scripts.Count == 0 && !hasVise && !hasRpf)
            {
                entry.Compatible = false;
                entry.StatusText = $"Incompatible: No .dll, .asi, .luau, .rpf, or vise.mod.json inside {ext}";
                return entry;
            }
            foreach (var b in binaries) entry.Notes.Add(Path.GetFileName(b));
            foreach (var s in scripts) entry.Notes.Add(Path.GetFileName(s));
            entry.Compatible = true;
            entry.StatusText = $"Compatible ({binaries.Count} DLL/ASI, {scripts.Count} scripts)";
        }
        catch (Exception ex)
        {
            entry.Compatible = false;
            entry.StatusText = $"Incompatible: Failed to inspect {ext} ({ex.Message})";
        }
        return entry;
    }

    private static ModEntry InspectSubfolder(string dirPath, string name)
    {
        var entry = new ModEntry { Id = $"dir:{name}", Name = name, SourcePath = dirPath, Kind = "Folder Pack" };
        var hasVise = File.Exists(Path.Combine(dirPath, "vise.mod.json"));
        if (hasVise) entry.Kind = "VISE Package";
        var allFiles = Directory.GetFiles(dirPath, "*.*", SearchOption.AllDirectories);
        var binaries = allFiles.Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)).ToList();
        var scripts = allFiles.Where(f => f.EndsWith(".luau", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).ToList();
        bool hasRpf = allFiles.Any(f => f.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));

        if (binaries.Count == 0 && scripts.Count == 0 && !hasVise && !hasRpf)
        {
            entry.Compatible = false;
            entry.StatusText = "Incompatible: Empty or no recognized mod files in folder";
            return entry;
        }
        foreach (var b in binaries)
        {
            entry.Notes.Add(Path.GetFileName(b));
            var pe = CheckPe64(b);
            if (!pe.ok)
            {
                entry.Compatible = false;
                entry.StatusText = $"Incompatible ({Path.GetFileName(b)}): {pe.reason}";
                return entry;
            }
        }
        entry.Compatible = true;
        entry.StatusText = $"Compatible ({binaries.Count} DLL/ASI, {scripts.Count} scripts)";
        return entry;
    }

    private static (bool ok, string reason) CheckPe64(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            return CheckPe64Stream(fs);
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    private static (bool ok, string reason) CheckPe64Stream(Stream s)
    {
        var buf = new byte[4096];
        int read = s.Read(buf, 0, buf.Length);
        if (read < 64 || buf[0] != 'M' || buf[1] != 'Z')
            return (false, "Not a valid Windows DLL/ASI (missing MZ header)");
        int peOffset = BitConverter.ToInt32(buf, 0x3C);
        if (peOffset < 0 || peOffset + 6 > read)
            return (false, "Invalid PE header offset");
        if (buf[peOffset] != 'P' || buf[peOffset + 1] != 'E' || buf[peOffset + 2] != 0 || buf[peOffset + 3] != 0)
            return (false, "Missing PE signature");
        ushort machine = BitConverter.ToUInt16(buf, peOffset + 4);
        if (machine == 0x014C)
            return (false, "32-bit x86 binary (64-bit x64 required)");
        if (machine != 0x8664)
            return (false, $"Unsupported architecture 0x{machine:X4} (x64 required)");
        return (true, "x64");
    }

    /// <summary>
    /// Stages only enabled & compatible mods into root\mods-active and returns (modsActiveDir, enabledCount).
    /// </summary>
    public static (string activeDir, int enabledCount) StageActiveMods(string root, ModsConfig cfg)
    {
        var activeDir = Path.Combine(root, "mods-active");
        var items = ScanFolder(cfg).Where(m => m.Enabled && m.Compatible).ToList();

        // Build fingerprint so large archives (e.g. 425MB .7z) don't re-extract on every launch
        var sig = string.Join("|", items.Select(m =>
        {
            long len = File.Exists(m.SourcePath) ? new FileInfo(m.SourcePath).Length : 0;
            long ticks = File.Exists(m.SourcePath) ? File.GetLastWriteTimeUtc(m.SourcePath).Ticks : (Directory.Exists(m.SourcePath) ? Directory.GetLastWriteTimeUtc(m.SourcePath).Ticks : 0);
            return $"{m.Id}:{len}:{ticks}";
        }));
        var stampPath = Path.Combine(activeDir, ".staged-sig.txt");
        if (Directory.Exists(activeDir) && File.Exists(stampPath) && File.ReadAllText(stampPath) == sig)
            return (activeDir, items.Count);

        if (Directory.Exists(activeDir))
        {
            try { Directory.Delete(activeDir, true); } catch { }
        }
        Directory.CreateDirectory(activeDir);

        foreach (var item in items)
        {
            try
            {
                if (item.SourcePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    if (item.Kind == "VISE ZIP Pack")
                    {
                        var pkgDir = Path.Combine(activeDir, "packages", item.Name);
                        Directory.CreateDirectory(pkgDir);
                        ZipFile.ExtractToDirectory(item.SourcePath, pkgDir, true);
                    }
                    else
                    {
                        ZipFile.ExtractToDirectory(item.SourcePath, activeDir, true);
                    }
                }
                else if (item.SourcePath.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) || item.SourcePath.EndsWith(".rar", StringComparison.OrdinalIgnoreCase))
                {
                    var dst = item.Kind.StartsWith("VISE ", StringComparison.Ordinal)
                        ? Path.Combine(activeDir, "packages", item.Name)
                        : activeDir;
                    Directory.CreateDirectory(dst);
                    using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "tar.exe",
                        Arguments = $"-xf \"{item.SourcePath}\" -C \"{dst}\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                    p?.WaitForExit(120000);
                }
                else if (File.Exists(item.SourcePath))
                {
                    File.Copy(item.SourcePath, Path.Combine(activeDir, Path.GetFileName(item.SourcePath)), true);
                }
                else if (Directory.Exists(item.SourcePath))
                {
                    var dst = item.Kind == "VISE Package"
                        ? Path.Combine(activeDir, "packages", Path.GetFileName(item.SourcePath))
                        : activeDir;
                    CopyDir(item.SourcePath, dst);
                }
            }
            catch { }
        }

        // Flatten nested bin\ inside mods-active if a ZIP (like ViceHook) packaged files under bin\
        var nestedBin = Path.Combine(activeDir, "bin");
        if (Directory.Exists(nestedBin))
        {
            CopyDir(nestedBin, activeDir);
            try { Directory.Delete(nestedBin, true); } catch { }
        }

        try { File.WriteAllText(stampPath, sig); } catch { }
        return (activeDir, items.Count);
    }

    private static void CopyDir(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src))
            File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(src))
            CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
    }

    public static async Task<string> InstallCheatMenuAsync(ModsConfig cfg)
    {
        Directory.CreateDirectory(cfg.ModsFolder);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SecretWarsLauncher/2.0");

        var downloads = new (string file, string url)[]
        {
            ("ViceHook-0.38.0-windows-x64.zip", "https://github.com/0x000NULL/vicehook/releases/download/v0.38.0/ViceHook-0.38.0-windows-x64.zip"),
            ("Kerosene-0.15.0-alpha-larp.zip", "https://github.com/ACDevkit/Kerosene/releases/download/v0.15.0-alpha/Kerosene-0.15.0-alpha-larp.zip")
        };

        var saved = new List<string>();
        foreach (var (file, url) in downloads)
        {
            var dst = Path.Combine(cfg.ModsFolder, file);
            var bytes = await http.GetByteArrayAsync(url);
            await File.WriteAllBytesAsync(dst, bytes);
            cfg.EnabledMap[file] = true;
            saved.Add(file);
        }
        return $"Installed & enabled: {string.Join(", ", saved)}";
    }
}
