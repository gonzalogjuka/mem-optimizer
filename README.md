# MemOptimizer

**Safe** RAM diagnostics and optimization for Windows 10/11 x64.

It ships as a desktop app (`MemOptimizer.exe`) and a command-line tool (`mem-optimizer.exe`). The interface is in Spanish.

![Diagnostics: what is slowing your RAM down and how to fix it](docs/images/diagnostico.png)

## What it does

- **Finds why your RAM underperforms**: XMP/EXPO disabled, single-channel setups, mixed modules, low memory, a misconfigured page file, memory leaks and more. It explains how to fix each one.
- **Frees RAM instantly** with one click: *Liberar RAM ahora* (Free RAM now). Each step is also available on its own: combine identical pages, trim programs, empty caches.
- **Manages programs**: per-program memory priority (e.g. Discord or Steam on low while you play) and startup programs.
- **Checks your gaming setup**: monitor refresh rate, power plan, background recording and Game Mode. Advice only.
- **Tests your RAM** with Windows Memory Diagnostic and shows the result.

## Safety

- It always runs as administrator, so Windows asks for permission when you open it.
- The scan is read-only: it never changes anything.
- Every action asks for confirmation. Nothing runs automatically in the background.
- Critical Windows processes are never touched.
- Settings are backed up before any change, and every action is logged to `%LOCALAPPDATA%\MemOptimizer\actions.log`.
- No network access, no telemetry; it only uses Windows APIs.

## Download

Get `MemOptimizer.exe` from the [latest release](https://github.com/gonzalogjuka/mem-optimizer/releases/latest) and run it. No installation needed. If SmartScreen warns you, click *More info → Run anyway* (the executable is not signed).

There are two editions of each program. They do the same:

| File | Size | Needs |
|---|---|---|
| `MemOptimizer.exe` | 67 MB | Nothing |
| `MemOptimizer-lite.exe` (from 0.3.0) | 1 MB | [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64) |

If you don't know whether you have .NET, take the first one.

Releases are built on GitHub from this code. To check a download: `gh attestation verify MemOptimizer.exe --repo gonzalogjuka/mem-optimizer`. What changed in each version is in the [changelog](CHANGELOG.md).

## Usage

Open `MemOptimizer.exe`; it scans your PC on startup. To free RAM, go to **Herramientas** (Tools) and click **Liberar RAM ahora (todo)** (Free RAM now).

![Tools: free RAM at once or step by step](docs/images/herramientas.png)

From the command line:

```powershell
mem-optimizer scan          # diagnostics
mem-optimizer free          # free RAM now
mem-optimizer help          # all commands
```

The tool asks for administrator permission by itself and prints the result in the same terminal. Every action accepts `--dry-run` to show what it would do without changing anything.

## Build

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
.\publish.ps1
```

The executables go to `dist\`: the full ones include .NET and the `-lite` ones don't.

To release a version: set it in `Directory.Build.props`, add its section to `CHANGELOG.md` and push a `vX.Y.Z` tag. GitHub runs the tests, builds and publishes.

## License

[MIT](LICENSE)
