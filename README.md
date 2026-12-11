# SecretWars — GTA VI PC Multi-Build Launcher

> **Name Change Notice:** This project was previously named **Doomsday**. We renamed the repository, folder, launcher (`SecretWarsLauncher.exe`), and branding to **SecretWars** because another project already uses the name *Doomsday*.

**SecretWars** is a portable, red-and-black multi-build launcher for running GTA VI (Xbox Series) on Windows PC, bundling **Vodka (v0.5.5)** as the main build alongside **SecretWars (`bin\secretwars.exe`, LarpCity `v1.3.1-rc.4`)**.

## Bundled Builds (Isolated Per-Build Caches, Shared Saves)
1. **Vodka (`v0.5.5`)** — Main build (`bin\vodka\vodka.exe`, `cache\vodka`): Warm Pipeline Manifest, Red Smoke Fix, RR Moiré Fix, +27% city CPU speedup, 8 GB VRAM DLSS Frame Gen hotfix + NVIDIA Streamline + MFG-Unlocker.
2. **SecretWars (`LarpCity v1.3.1-rc.4`)** — (`bin\secretwars.exe`, `cache\secretwars`): Latest `git.larpcity.xyz/larpcity/larp` Windows NVIDIA build.

## Features
- **Pre-Compile Shaders:** Multi-core `prepare-shaders --pipelines` warm-up directly from Home before playing.
- **One-Click Save Fix (`Fix Saves` / `Fix`):** Repairs container `{Name}~{FNV1a}` folder hashes and syncs saves across both `saves\` (LarpCity/SecretWars) and `saves\0009000000000001\00000000-0000-0000-0000-00007952987a\` (Vodka).
- **Drag & Drop Save `.zip` Import:** Drop any save `.zip` onto the **Saves** tab to back up current saves and install to both builds.
- **Full F10 Graphics & DLSS/FSR Settings:** Configure Resolution, Upscaler, Frame Generation, Reflex, Quality, and Ray Tracing directly in **Settings** (`data\7952987A\settings.ini` & `options.ini`) with **Default** and **Optimized (Auto-Detect PC)** presets.
- **PortWatch & BuildWatch Live Advisor + Compare Tab:** Live rankings, PC suitability recommendations, and per-build FPS comparison charts.

## Credits
- [skuza-oss/vodka](https://github.com/skuza-oss/vodka) (`v0.5.4`)
- [larpcity/larp](https://git.larpcity.xyz/larpcity/larp) (`v1.3.1-rc.4`)
- NVIDIA DLSS, AMD FidelityFX FSR.
