# SecretWars — GTA VI PC Multi-Build Launcher

> **Name Change Notice:** This project was previously named **Doomsday**. We renamed the repository, folder, launcher (`SecretWarsLauncher.exe`), and branding to **SecretWars** because another project already uses the name *Doomsday*.

**SecretWars** is a portable, red-and-black multi-build launcher for running GTA VI (Xbox Series) on Windows PC, bundling **Vodka (v0.6.1)**, **SecretWars (`bin\secretwars.exe`, LarpCity `v1.3.1-rc.4`)**, and **larp-more-better (`v0.8.1`)**.

## Bundled Builds (Isolated Per-Build Caches, Shared Saves)
1. **Vodka (`v0.6.1`)** — Main build (`bin\vodka\vodka.exe`, `cache\vodka`): Warm Pipeline Manifest, +27% city CPU speedup, 8 GB VRAM DLSS Frame Gen hotfix + NVIDIA Streamline + MFG-Unlocker.
2. **SecretWars (`LarpCity v1.3.1-rc.4`)** — (`bin\secretwars.exe`, `cache\secretwars`): Latest `git.larpcity.xyz/larpcity/larp` Windows NVIDIA build.
3. **larp-more-better (`v0.8.1`)** — (`bin\lmb\larp.exe`, `cache\larp-more-better`): RenoDX HDR, Beer weather & RR, Streamline FG, XeSS 3.0.2, and CAS sharpening.

## Features
- **In-Launcher Updater:** Automatically checks for updates on startup and shows **Update Available** when a newer Vodka, SecretWars, or larp-more-better release is out (preserves `cache\` and `data\`).
- **Pre-Compile Shaders:** Multi-core `prepare-shaders --pipelines` warm-up directly from Home before playing.
- **Automatic Save Repair & Load Save:** Auto-repairs containers before every launch and after every exit, syncs across builds, and supports Drag & Drop `.zip` save import.
- **Full F10 Graphics & DLSS/FSR Settings:** Dynamically reads `data\7952987A\settings.ini` with **Default** and **Optimized (Auto-Detect PC)** presets.
- **PortWatch & BuildWatch Live Advisor + Compare Tab:** Live rankings, PC suitability recommendations, and per-build FPS comparison charts.

## Credits
- [skuza-oss/vodka](https://github.com/skuza-oss/vodka)
- [larpcity/larp](https://git.larpcity.xyz/larpcity/larp)
- [larp-more-better/larp-more-better](https://github.com/larp-more-better/larp-more-better)
- NVIDIA DLSS, AMD FidelityFX FSR, Intel XeSS.
