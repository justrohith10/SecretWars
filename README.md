# SecretWars — GTA VI PC Multi-Build Launcher

> **Name Change Notice:** This project was previously named **Doomsday**. We renamed the repository, folder, launcher (`SecretWarsLauncher.exe`), and branding to **SecretWars** because another project already uses the name *Doomsday*.

**SecretWars** is a portable, red-and-black multi-build launcher for running GTA VI (Xbox Series) on Windows PC, bundling **Vodka (v0.5.4)** as the main build alongside **Doomsday (CNF)**, **LARP-AMD (4.6.1)**, and **CNF-Larp (Backup)**.

## Bundled Builds (Isolated Per-Build Caches, Shared Saves)
1. **Vodka (`v0.5.4`)** — Main build (`bin\vodka\vodka.exe`, `cache\vodka`): +27% city CPU speedup, 8 GB VRAM DLSS Frame Gen hotfix, compile RAM guard, and 94 shader replacements.
2. **Doomsday (`CNF`)** — (`bin\doomsday.exe`, `cache\doomsday`): CNF runtime with F9/F10 overlay.
3. **LARP-AMD (`4.6.1`)** — (`bin\larp-amd\larp.exe`, `cache\larp-amd`): AMD RX 6000/9070 XT crash fixes, FSR/XeSS Frame Gen, water & shadow fixes.
4. **CNF-Larp (`Backup`)** — (`bin\larp.exe`, `cache\larp`): Upstream CNF backup runtime.

## Features
- **One-Click Save Fix (`Fix Saves` / `Fix`):** Repairs container `{Name}~{FNV1a}` folder hashes from each `manifest` and removes stale `.new`/`.gone` folders (with automatic backup).
- **Drag & Drop Save `.zip` Import:** Drop any save `.zip` onto the **Saves** tab to back up current saves and install cleanly.
- **Full F10 Graphics & DLSS/FSR Settings:** Configure Resolution, Upscaler, Frame Generation, Reflex, Quality, and Ray Tracing directly in **Settings** (synced to `data\7952987A\settings.ini` & `options.ini`) with **Default** and **Optimized (Auto-Detect PC)** presets.
- **PortWatch & BuildWatch Live Advisor:** Fetch live rankings and get hardware-matched build recommendations.
- **Compare Tab:** Automatic per-build FPS & frametime recording with comparison table, bar chart, and timeline graph.

## Credits
- [skuza-oss/vodka](https://github.com/skuza-oss/vodka) (`v0.5.4`)
- [iceboerg00/larp-amd](https://github.com/iceboerg00/larp-amd) (`amd-4.6.1`)
- Upstream `CNF-Larp` contributors, NVIDIA DLSS, AMD FidelityFX FSR.
