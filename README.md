<p align="center">
  <img src="docs/assets/banner.png" alt="QuickBar — Liquid Glass Taskbar & Floating Utility Bar for Windows" width="100%" />
</p>

<p align="center">
  <a href="https://github.com/Maksud627/QuickBar/releases/latest">
    <img src="https://img.shields.io/github/v/release/Maksud627/QuickBar?style=for-the-badge&color=38bdf8&label=Download" alt="Latest Release" />
  </a>
  <a href="https://github.com/Maksud627/QuickBar/releases">
    <img src="https://img.shields.io/github/downloads/Maksud627/QuickBar/total?style=for-the-badge&color=4ade80" alt="Total Downloads" />
  </a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?style=for-the-badge&logo=windows11&logoColor=white" alt="Windows 10 & 11" />
  <img src="https://img.shields.io/badge/.NET-10%20WPF-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10 WPF" />
  <a href="LICENSE">
    <img src="https://img.shields.io/github/license/Maksud627/QuickBar?style=for-the-badge&color=a78bfa" alt="MIT License" />
  </a>
</p>

<p align="center">
  <strong>A native, ultra-lightweight Liquid Glass utility bar for Windows 10 &amp; 11.</strong><br />
  Instant hardware-level global microphone mute, 1-click audio device switching, live CPU/GPU/RAM/Disk/Network stats, and DDC/CI display controls — docked cleanly in your taskbar or floating anywhere without stealing focus.
</p>

<p align="center">
  <a href="#-download"><strong>Download v1.0.0</strong></a> ·
  <a href="#-features">Features</a> ·
  <a href="#-screenshots">Screenshots</a> ·
  <a href="#-controls--shortcuts">Shortcuts</a> ·
  <a href="#-build-from-source">Build from Source</a>
</p>

---

## ✨ Why QuickBar?

Ever been on a Zoom, Google Meet, Discord, Slack, or Teams call and scrambled to find the right tab just to mute your mic—or opened Windows Settings just to switch headphones or dim an external monitor?

**QuickBar** puts all of your daily controls into sleek **Liquid Glass** pills that stay one click (or one hotkey) away:

- **Zero Electron / Chromium bloat** — pure native C# / WPF (.NET 10) calling Windows Core Audio, NVML, PDH, WMI, and DDC/CI directly.
- **Zero focus stealing** — uses `WS_EX_NOACTIVATE` so clicking mute, scrolling volume, or dragging the bar never pulls keyboard focus out of your IDE, browser, or fullscreen game.
- **Adapts to your taskbar** — docks cleanly inside **both vertical and horizontal** Windows taskbars (splitting Stats & Controls so your open app icons stay untouched) or switches to a draggable floating pill in one click.

---

## 📸 Screenshots

### Floating Liquid Glass Mode
<p align="center">
  <img src="docs/assets/floating-pill.png" alt="QuickBar Floating Liquid Glass Twin Pills" />
</p>

### Split Taskbar-Docked Mode (Vertical Taskbar)
> Docks **Stats** in the upper empty space of your taskbar and **Controls** directly above the system tray—zero overlap with your pinned or running apps.

| Upper Taskbar — Live System Monitor | Lower Taskbar — Global Controls |
| :---: | :---: |
| <img src="docs/assets/taskbar-upper-stats.png" alt="QuickBar Upper Taskbar Stats Pill" height="280" /> | <img src="docs/assets/taskbar-lower-controls.png" alt="QuickBar Lower Taskbar Controls Pill" height="280" /> |

---

## 🚀 Features

### 🎙️ Global Microphone Mute & Voice Meter
- **True OS-level mute (WASAPI)** — mutes all active recording devices simultaneously (or just your default mic), keeping Discord, Zoom, Meet, Slack, Teams, and browsers instantly synced in both directions.
- **High-visibility status** — unmistakable crimson glass pill when muted; live green voice-activity bar when speaking.
- **Customizable global hotkey** — defaults to `Ctrl + Shift + M` (rebind to any combo in one click) with an optional gentle synthesized chime on mute/unmute.
- **Scroll-wheel mic gain** — scroll directly over the mic button to fine-tune input volume.

### 🔊 Speaker Volume & 1-Click Audio Device Switcher
- **Left-click** to mute/unmute; **mouse wheel** over the speaker icon to smoothly adjust volume with a non-intrusive floating toast.
- **Click the `<` / `^` chevron** beside Mic or Sound to open the frosted Audio popover with output/mic sliders, **1-click default Playback & Recording device switching**, and quick links to Windows Volume Mixer & Sound Settings.

### 📊 Live System Monitor (CPU · GPU · RAM · Disk · Network)
- **CPU %** — low-overhead `GetSystemTimes` sampling.
- **GPU % + Temp + VRAM** — direct native **NVIDIA NVML** (`nvml.dll`, <0.2ms overhead) with automatic **Windows PDH** (`GPU Engine`) fallback for AMD and Intel GPUs.
- **RAM %** — live usage percentage plus exact Used / Total GB in the flyout.
- **Disk Activity %** — real-time Disk I/O utilization (`100 - % Idle Time`) matching Windows Task Manager, plus live Read/Write throughput (`R / W`).
- **Network Speed** — color-coded **Download (`↓` emerald)** and **Upload (`↑` sky blue)** speeds across active interfaces.

### 🌙 Display & Focus Hub (Moon Button)
- **Per-Monitor Brightness Sliders** — supports both **external monitors via DDC/CI (`dxva2.dll`)** and **built-in laptop panels via WMI**, plus scroll-wheel quick brightness right on the Moon button.
- **Keep Awake (Caffeine)** — prevents display/system sleep with a subtle amber indicator dot when active.
- **Screen Off** — puts monitors to sleep safely with a brief click-release delay.
- **Night Light & Do Not Disturb** — quick shortcuts to Windows Night Light, Notifications/Focus, and Display Settings.

### 🧲 Smart Docking, Edge Snapping & System Tray
- **Auto-dock in taskbar** (vertical or horizontal) with **rail-locked dragging** so you can slide either capsule to your preferred spot.
- **Fullscreen-aware** — automatically hides when a fullscreen game or video covers the taskbar, and reappears the moment you exit.
- **System tray icon** — dynamically turns red/slashed when muted; supports **Start with Windows** (`HKCU\...\Run`).

---

## 📥 Download

Grab the latest single-file executable from the **[GitHub Releases](https://github.com/Maksud627/QuickBar/releases/latest)** page — **no installer required**:

| Package | Size | Requirements | Best For |
| :--- | :---: | :--- | :--- |
| **[`QuickBar-v1.0.0-win-x64-standalone.exe`](https://github.com/Maksud627/QuickBar/releases/latest)** | ~72 MB | None (Windows 10/11 x64) | **Most users** — works out of the box on any PC |
| **[`QuickBar-v1.0.0-win-x64-net10.exe`](https://github.com/Maksud627/QuickBar/releases/latest)** | ~0.8 MB | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) | Developers / machines with .NET 10 installed |

> **Tip:** Move `QuickBar.exe` to a permanent folder (e.g., `C:\Tools\QuickBar\`), run it, then click the **Stats pill → Start with Windows** so it launches automatically every time you boot.

---

## ⌨️ Controls & Shortcuts

| Action | Result |
| :--- | :--- |
| **`Ctrl + Shift + M`** *(customizable)* | Global Microphone Mute / Unmute from any app or game |
| **Click Mic circle** | Toggle Global Microphone Mute |
| **Scroll on Mic circle** | Adjust microphone input gain (`±5%`) |
| **Click Sound circle** | Toggle Speaker Mute |
| **Scroll on Sound circle** | Adjust master output volume (`±4%`) |
| **Click `<` / `^` chevron** | Open Audio Volume & 1-Click Device Switcher |
| **Click Moon circle** | Open Display Brightness, Keep Awake, Screen Off & Focus |
| **Scroll on Moon circle** | Adjust brightness across all controllable monitors (`±6%`) |
| **Click Stats pill / Right-click bar** | Open System Monitor details & QuickBar Settings |
| **Drag 6-dot handle** | Slide along taskbar rail (docked) or snap to screen edges (floating) |
| **Left / Middle-click Tray Icon** | Toggle QuickBar visibility / Toggle Mic Mute |

---

## 🛠️ Build from Source

Requires **Windows 10/11** and the **[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)**.

```powershell
git clone https://github.com/Maksud627/QuickBar.git
cd QuickBar

# Build Release
dotnet build QuickBar.csproj -c Release

# Or publish a standalone single-file executable
dotnet publish QuickBar.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

---

## 🗺️ Roadmap

- [ ] Per-app volume mixer sliders inside the Audio popover
- [ ] Optional Push-to-Talk (PTT) hotkey mode
- [ ] Direct Windows Night Light & Do Not Disturb 1-click toggles
- [ ] Custom accent themes & compact single-pill preset
- [ ] Winget / Scoop manifest for 1-line CLI installation

---

## 🤝 Contributing & Support

Contributions, bug reports, and feature ideas are always welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).

If **QuickBar** saves you a few panicked seconds on calls every day, consider giving the repo a **⭐ Star** so others can discover it!

---

## 📄 License

Released under the [MIT License](LICENSE) © 2026 [Md Maksudul Haque](https://github.com/Maksud627).
