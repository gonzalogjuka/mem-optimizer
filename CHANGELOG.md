# Changelog

## 0.3.0

### New

- **Lite edition**: `MemOptimizer-lite.exe` is a 1 MB download and does the same. It needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64). There is also `mem-optimizer-lite.exe` for the command line. If you don't know whether you have .NET, take the regular files.
- Screenshots in the README.

### Changed

- The regular files are smaller too: the app goes from 78 to 67 MB. They still need nothing installed.

### Good to know

- The files are not signed. If SmartScreen appears, click *More info → Run anyway*.
- Windows 10/11 x64. The interface is in Spanish.

## 0.2.0

**MemOptimizer now always runs as administrator.** There is no separate administrator mode anymore: Windows asks for permission once, when it starts, and every action works.

### New

- **Gaming check** in the diagnostics: monitors running below their maximum refresh rate, power plans that limit the processor, background recording and Game Mode. It only advises; it changes nothing.
- **Test your RAM** from the *Herramientas* tab, using Windows Memory Diagnostic.
- `mem-optimizer version`.

### Changed

- The command-line tool asks for permission by itself and shows the result in the same terminal. Pipes, redirections and exit codes keep working.
- The app no longer lets you start an action while another one is running.
- Releases are now tested and built on GitHub. You can check where a file came from with `gh attestation verify MemOptimizer.exe --repo gonzalogjuka/mem-optimizer`.

### Good to know

- Scripts that call `mem-optimizer` also need administrator permission now, even to scan. Without it, they fail with exit code 1.
- The files are not signed. If SmartScreen appears, click *More info → Run anyway*.
- Windows 10/11 x64. The interface is in Spanish.

## 0.1.0

First public release.
