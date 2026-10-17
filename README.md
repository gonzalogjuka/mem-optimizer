# MemOptimizer

**Safe** RAM diagnostics and optimization for Windows 10/11 x64.

It ships as a desktop app (`MemOptimizer.exe`) and a command-line tool (`mem-optimizer.exe`). The interface is in Spanish.

## What it does

- **Finds why your RAM underperforms**: XMP/EXPO disabled, single-channel setups, mixed modules, low memory, a misconfigured page file, memory leaks and more. It explains how to fix each one.
- **Frees RAM instantly** with one click: *Liberar RAM ahora* (Free RAM now). Each step is also available on its own: combine identical pages, trim programs, empty caches.
- **Manages programs**: per-program memory priority (e.g. Discord or Steam on low while you play) and startup programs.
- **Tests your RAM** with Windows Memory Diagnostic and shows the result.

## Safety

- The scan is read-only: it never changes anything.
- Every action asks for confirmation. Nothing runs automatically in the background.
- Critical Windows processes are never touched.
- Settings are backed up before any change, and every action is logged to `%LOCALAPPDATA%\MemOptimizer\actions.log`.
- No network access, no telemetry; it only uses Windows APIs.

## Download

Get `MemOptimizer.exe` from the [latest release](https://github.com/gonzalogjuka/mem-optimizer/releases/latest) and run it. No installation needed. If SmartScreen warns you, click *More info → Run anyway* (the executable is not signed).

## Usage

Open `MemOptimizer.exe`; it scans your PC on startup. To free RAM, go to **Herramientas** (Tools) and click **Liberar RAM ahora (todo)** (Free RAM now). Some actions need administrator rights; the app offers to restart itself elevated.

From the command line:

```powershell
mem-optimizer scan          # diagnostics
mem-optimizer free          # free RAM now (as administrator)
mem-optimizer help          # all commands
```

Every action accepts `--dry-run` to show what it would do without changing anything.

## Build

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
.\publish.ps1
```

The executables go to `dist\` and don't need .NET installed.

## License

[MIT](LICENSE)
