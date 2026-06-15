# OllamaGuard

[![CI](https://github.com/mlauf-labs/ollama_guard/actions/workflows/ci.yml/badge.svg)](https://github.com/mlauf-labs/ollama_guard/actions/workflows/ci.yml)
[![License: Apache-2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)

A small Windows tray tool that **pauses Ollama while you game** and brings it back automatically
afterwards. It is meant for a PC that doubles as an Ollama server in a fleet (e.g. the multi-server
setup used by `saga-core`) *and* as a gaming machine.

When gaming is detected (or you toggle it manually), OllamaGuard:

1. **Blocks the network** via a Windows firewall rule — no *new* requests get through.
2. Waits a short **drain** window so an in-flight request can finish.
3. **Stops the Ollama processes** (`ollama app.exe` + `ollama.exe`) — fully freeing GPU/VRAM.

When gaming ends it reverses the order: **start Ollama → wait until healthy → reopen the firewall**.

No changes are needed on the `saga-core` side: its Ollama pool already fails over to the other
servers when one becomes unreachable (`connect_timeout`/`cooldown_seconds`) and re-adds it on the
next health probe.

It also **keeps the PC awake while Ollama is serving requests** (optional, on by default). Windows
decides standby by input-idle time, not GPU load, so a long headless generation could otherwise be
cut off by sleep — Ollama itself has no such protection. Activity is detected from established
connections on the Ollama port; `SetThreadExecutionState` then holds the system awake (optionally in
*away mode*: display off, system keeps running) until a configurable grace period after the last
request.

## How gaming is detected

- **Fullscreen / DirectX games** via the OS notification state (`SHQueryUserNotificationState`) —
  no hardcoded game list.
- **A process watchlist** (Settings) for borderless-windowed games that don't report true
  fullscreen.
- **Hysteresis**: the signal must hold for *Pause delay* seconds before pausing, and be absent for
  *Resume delay* seconds before resuming — so a brief blip doesn't flap the server.
- A manual **"Force gaming"** toggle in the tray always wins.

## Two network layers (important)

Ollama's own *"Expose to network"* setting (`OLLAMA_HOST=0.0.0.0`) and the **Windows firewall** are
separate. OllamaGuard leaves `OLLAMA_HOST` alone (keep it on `0.0.0.0`) and gates access through its
own firewall rule, so it never has to restart Ollama just to change the binding.

## Setup

1. **Build / run** (requires the .NET 10 SDK; the project targets `net10.0-windows`):
   ```powershell
   dotnet build OllamaGuard.sln -c Release
   ```
   or produce a standalone exe:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
   # -> publish\OllamaGuard.exe
   ```

2. **Firewall gate (once, as admin)** — registers elevated scheduled tasks so the app can toggle
   the firewall without a UAC prompt. Easiest: open **Settings → "Set up firewall (admin)…"** and
   confirm the UAC prompt (this runs `setup.ps1`, which the publish step places next to the exe).
   Or run it manually:
   ```powershell
   # In an elevated PowerShell:
   powershell -ExecutionPolicy Bypass -File scripts\setup.ps1            # default port 11434
   powershell -ExecutionPolicy Bypass -File scripts\setup.ps1 -Port 1234 # custom port
   ```
   Uninstall with `-Remove`. If you skip this step, leave **"Also block network via Windows
   firewall"** unchecked in Settings — OllamaGuard will then only stop/start the process (which
   already closes the port).

3. **Run OllamaGuard.** It lives in the system tray. Right-click for status, *Force gaming*,
   *Auto gaming detection*, *Settings…* and *Exit*. Enable *Start with Windows* in Settings to
   launch it at login.

## Settings

| Setting | Default | Meaning |
|---|---|---|
| Automatic gaming detection | on | Master switch for auto pause/resume |
| Detect fullscreen / DirectX games | on | Use the OS fullscreen signal |
| Extra game processes | — | Watchlist for borderless-window games |
| Pause delay (s) | 10 | Hold time before pausing |
| Resume delay (s) | 30 | Idle time before resuming |
| Drain before kill (s) | 5 | Wait after firewall block before stopping Ollama |
| Block network via firewall | on | Requires `scripts\setup.ps1` |
| Ollama port | 11434 | Must match `setup.ps1 -Port` |
| Ollama app path | auto | Override if not under `%LOCALAPPDATA%\Programs\Ollama` |
| Start with Windows | off | HKCU Run-key autostart |

Settings live at `%APPDATA%\OllamaGuard\settings.json`; logs at `%APPDATA%\OllamaGuard\logs`.

## Resource usage

Designed to be invisible while you game:

- **CPU**: one timer tick every 5 s (10 s while paused/gaming). A tick is a fullscreen-state P/Invoke
  plus, only when *online*, a TCP-table scan; both are sub-millisecond. Measured idle CPU over a
  long-running instance: **~0 %**. The TCP scan and (for fullscreen games) the process-watchlist scan
  are skipped entirely while gaming.
- **RAM**: the process working set is released via `EmptyWorkingSet` after startup, when entering
  gaming/pause, and when the window is hidden — dropping the physical footprint from ~150 MB to a few
  MB while idle (pages re-fault on demand). Committed memory is unchanged. Workstation, non-concurrent
  GC keeps the heap small.
- The settings window is created lazily on first open, not at startup.

## Project layout

```
src/OllamaGuard.Core/      platform-neutral logic (settings, process control, firewall gate, engine)
src/OllamaGuard.Windows/   WPF tray app + Win32 gaming detection
tests/OllamaGuard.Tests/   xUnit tests (engine ordering, hysteresis, settings, watchlist)
scripts/setup.ps1          one-time elevated firewall/scheduled-task setup
scripts/publish.ps1        single-file self-contained publish
```

## Tests

```powershell
dotnet test OllamaGuard.sln
```
