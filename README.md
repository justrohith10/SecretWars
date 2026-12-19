# SecretWars — GTA VI PC Multi-Build Launcher

> **Name Change Notice:** This project was previously named **Doomsday**. We renamed the repository, folder, launcher (`SecretWarsLauncher.exe`), and branding to **SecretWars** because another project already uses the name *Doomsday*.

**SecretWars** is a portable, red-and-black multi-build launcher for running GTA VI (Xbox Series) on Windows PC, bundling **Vodka (v0.6.1)**, **SecretWars (`bin\secretwars.exe`, LarpCity `v1.3.1-rc.4`)**, and **Yotikz (`v3.1`)**.

## Bundled Builds (Isolated Per-Build Caches, Shared Saves)
1. **Vodka (`v0.6.1`)** — Main build (`bin\vodka\vodka.exe`, `cache\vodka`): Warm Pipeline Manifest, +27% city CPU speedup, 8 GB VRAM DLSS Frame Gen hotfix + NVIDIA Streamline + MFG-Unlocker.
2. **SecretWars (`LarpCity v1.3.1-rc.4`)** — (`bin\secretwars.exe`, `cache\secretwars`): Latest `git.larpcity.xyz/larpcity/larp` Windows NVIDIA build.
3. **Yotikz (`v3.1`)** — (`bin\yotikz\yotikz.exe`, `cache\yotikz`): Tuned for 8 GB GPU / 16 GB RAM PCs with low-VRAM streaming & pause/map stability fixes.

## Features
- **In-Launcher Updater:** Automatically checks for updates on startup and shows **Update Available** when a newer Vodka, SecretWars, or Yotikz release is out (preserves `cache\` and `data\`).
- **Pre-Compile Shaders:** Multi-core `prepare-shaders --pipelines` warm-up directly from Home before playing.
- **Automatic Save Repair & Load Save:** Auto-repairs containers before every launch and after every exit, syncs across Vodka and SecretWars/Yotikz, and supports Drag & Drop `.zip` save import.
- **Full F10 Graphics & DLSS/FSR Settings:** Dynamically reads `data\7952987A\settings.ini` with **Default** and **Optimized (Auto-Detect PC)** presets.
- **PortWatch & BuildWatch Live Advisor + Compare Tab:** Live rankings, PC suitability recommendations, and per-build FPS comparison charts.

## Credits
- [skuza-oss/vodka](https://github.com/skuza-oss/vodka)
- [larpcity/larp](https://git.larpcity.xyz/larpcity/larp)
- [Kosko4578/yotikz](https://github.com/Kosko4578/yotikz)
- NVIDIA DLSS, AMD FidelityFX FSR.
