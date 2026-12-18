# Changelog

All notable changes to **QuickBar** are documented in this file.

## [v1.0.0] — 2026-12-19

### Added
- **Liquid Glass UI** with twin frosted capsules, glossy top refraction sheen, crisp ClearType display typography, and custom slim glass scrollbars.
- **Taskbar Docking & Split Mode** — auto-detects vertical and horizontal Windows taskbars, docks cleanly inside the taskbar (with independent upper Stats and lower Controls capsules so middle app icons remain untouched), or switches seamlessly to a draggable Floating Pill with edge/center snapping.
- **Global Microphone Mute & Voice Activity Meter** — native Windows Core Audio (WASAPI) mute across all active capture devices (or default mic only), customizable global hotkey (`Ctrl + Shift + M`), optional soft audio chime, live speaking bar, and scroll-to-adjust mic gain.
- **Speaker Volume & 1-Click Audio Device Switcher** — click to mute, scroll to adjust master volume, and open the glass flyout for output/mic sliders and instant default Playback & Recording device switching (`IPolicyConfig`).
- **Live System Monitor** — real-time **CPU %**, **GPU %** (direct NVIDIA NVML with temp & VRAM, plus Windows PDH fallback for AMD/Intel), **RAM %**, **Disk I/O Activity %** (with Read/Write throughput), and color-coded **Network Download/Upload** speeds.
- **Display & Focus Hub (Moon Button)** — per-monitor brightness sliders supporting both external monitors (**DDC/CI**) and built-in laptop panels (**WMI**), scroll-over-button quick brightness, **Keep Awake (Caffeine)**, **Screen Off**, **Night Light**, and **Do Not Disturb**.
- **Zero Focus Stealing & System Tray Integration** — `WS_EX_NOACTIVATE` overlay never steals keyboard focus from active apps or games, auto-hides during fullscreen apps, and includes a live mic-status tray icon with **Start with Windows**.
