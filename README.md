# SecretWars v2.0.0 — White & Gold Edition

**SecretWars v2.0.0** features a **White & Gold (Kintsugi)** desktop UI and bundles the top 3 Windows builds:

1. **Vodka Continued (`1.1.2`)** — Main build (`bin\vodka-continued\vodka-continued.exe`, `cache\vodka-continued`): CPU optimizations, MFG-Unlocker, Streamline FG, and optional Native renderer.
2. **VIctory Suspect (`v2.4.0 · NVIDIA Edition`)** — (`bin\suspect\victory-suspect.exe`, `cache\suspect`): mimalloc-v3, DLSS + DLSSNR, Streamline, and Intel XeSS.
3. **larp-more-better (`v0.8.1`)** — (`bin\lmb\larp.exe`, `cache\larp-more-better`): RenoDX HDR, Beer weather & RR, Streamline FG, XeSS 3.0.2, and CAS sharpening.

## Features
- **Permanent Save & Autosave Repair:** Converts junctioned save paths into a real writable directory, clears read-only flags, removes stale `.new`/`.gone` and incomplete version folders automatically before every launch and after every exit, and includes **Fix Saves** / **Load Save** / **Drag & Drop `.zip` import**.
- **In-Launcher Updater:** Automatically checks for updates on startup (`ClemEsBot1/vodka-continued`, `DKSus17/Suspect`, `larp-more-better/larp-more-better`) and shows **Update Available** only when a newer release is out.
- **Full F10 Graphics & DLSS/FSR Settings:** Dynamically reads `data\7952987A\settings.ini` with **Default** and **Optimized (Auto-Detect PC)** presets.
- **Compare Tab & PortWatch/BuildWatch Advisor:** Per-build FPS/frametime graphs and hardware-matched recommendations.

## Credits
- [ClemEsBot1/vodka-continued](https://codefloe.com/ClemEsBot1/vodka-continued) (`1.1.2`)
- [DKSus17/Suspect](https://github.com/DKSus17/Suspect) (`v2.4.0`)
- [larp-more-better/larp-more-better](https://github.com/larp-more-better/larp-more-better) (`v0.8.1`)
