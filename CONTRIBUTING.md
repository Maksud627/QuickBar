# Contributing to QuickBar

Thank you for your interest in improving **QuickBar**! Contributions of all sizes—bug fixes, UI polish, new hardware integrations, and documentation improvements—are warmly welcome.

## Prerequisites
- Windows 10 or Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

## Local Development
```powershell
git clone https://github.com/Maksud627/QuickBar.git
cd QuickBar
dotnet build QuickBar.csproj -c Release
```

Run the compiled app:
```powershell
.\bin\Release\net10.0-windows\QuickBar.exe
```

## Publishing a Single-File Executable
```powershell
# Self-contained (no .NET runtime required on target machine)
dotnet publish QuickBar.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish-standalone

# Lightweight (requires .NET 10 Desktop Runtime)
dotnet publish QuickBar.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish-net10
```

## Pull Request Guidelines
- Keep changes focused and clean; verify `dotnet build -c Release` succeeds with **0 warnings and 0 errors**.
- Ensure UI changes respect `WS_EX_NOACTIVATE` (no focus stealing) and work in both **Taskbar Docked** (vertical & horizontal) and **Floating Pill** modes.
- Open an issue first for major feature proposals so we can align on design.
