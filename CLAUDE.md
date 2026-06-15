# CLAUDE.md

Guidance for Claude / AI coding agents working in **OllamaGuard**. Read this before
making any change. Keep changes small, focused, and consistent with the conventions below.

## Project overview

OllamaGuard is a small **Windows system-tray tool** that **pauses Ollama while you game**
and restores it automatically afterwards, so a PC can serve as both an Ollama node in a
fleet and a gaming machine. When gaming starts it **blocks the network (Windows firewall)
→ drains in-flight requests → stops the Ollama processes** (freeing GPU/VRAM); when gaming
ends it reverses the order: **start Ollama → wait until healthy → reopen the firewall**.
It also optionally keeps the PC awake while Ollama is actively serving.

## Tech stack & requirements

- **.NET 10 SDK** (`net10.0` for Core, `net10.0-windows` for the app & tests).
- **C#**, nullable + implicit usings enabled, `LangVersion=latest`.
- **WPF + WinForms** tray UI (`CommunityToolkit.Mvvm`, `Hardcodet.NotifyIcon.Wpf`).
- **Windows-only.** Ships as a single-file, self-contained `win-x64` exe (no .NET install needed to run).
- Tests: **xUnit**.

## Repository structure

```
src/OllamaGuard.Core/      platform-neutral logic (settings, process control, firewall gate, guard engine)
src/OllamaGuard.Windows/   WPF tray app + Win32 gaming detection (the WinExe entry point)
tests/OllamaGuard.Tests/   xUnit tests (engine ordering, hysteresis, settings, watchlist)
scripts/setup.ps1          one-time elevated firewall / scheduled-task setup
scripts/publish.ps1        single-file self-contained publish (also copies setup.ps1 next to the exe)
OllamaGuard.sln            solution
```

## Build, test, run, publish

```powershell
dotnet restore
dotnet build OllamaGuard.sln -c Release
dotnet test  OllamaGuard.sln

# Standalone exe (canonical packaging — use this, do not hand-roll the publish command):
pwsh -ExecutionPolicy Bypass -File scripts/publish.ps1   # -> publish/OllamaGuard.exe (+ setup.ps1)
```

Always run `dotnet build -c Release` and `dotnet test` before proposing a change is done.
The build/tests must be green.

## Architecture & key constraints (watch out for these)

- **Pause/resume ordering is safety-critical and is unit-tested.** Pause = firewall block →
  drain → stop processes. Resume = start → health-check → reopen firewall. Don't reorder
  these steps or change the engine without updating `GuardEngineTests`.
- **Two separate network layers.** Ollama's own `OLLAMA_HOST=0.0.0.0` binding and the
  Windows firewall are independent. OllamaGuard **must leave `OLLAMA_HOST` alone** and gate
  access only via its firewall rule — so it never restarts Ollama merely to change binding.
- **Firewall toggling needs elevated scheduled tasks** registered by `scripts/setup.ps1`.
  `publish.ps1` must keep copying `setup.ps1` next to the exe (the in-app "Set up firewall"
  button runs it). Don't break that coupling.
- **Hysteresis matters.** Pause/Resume delays exist so a brief fullscreen blip doesn't flap
  the server. Preserve this behavior; the manual "Force gaming" toggle always wins.
- **Keep `OllamaGuard.Core` platform-neutral.** Win32 / P/Invoke / WPF code belongs in
  `OllamaGuard.Windows`. Don't pull Windows-only APIs into Core.
- **Resource discipline is a feature.** The tool is designed to be invisible while gaming:
  one cheap timer tick (5 s / 10 s when paused), `EmptyWorkingSet` to release RAM, lazy
  settings window, workstation non-concurrent GC. Don't add heavy background work, frequent
  polling, or large allocations.
- **Runtime data lives under `%APPDATA%\OllamaGuard\`** — `settings.json` and `logs/`.
  Never commit anything from there. The configured Ollama port must match `setup.ps1 -Port`.

## Coding conventions

- Match the surrounding style; nullable-aware code, no new warnings.
- Prefer the existing `Abstractions/` interfaces + DI seams over hardcoding platform calls,
  so logic stays testable. Add/adjust xUnit tests for behavior changes.
- No secrets in code or config. Build outputs (`bin/`, `obj/`, `publish/`, `.vs/`) are
  git-ignored — never commit them.

## Git workflow — branching, commits, pushing, PRs

**Branches are protected. `main` and `develop` require pull requests** (force-push and
deletion are blocked; only the repository **admin/owner** can bypass and push directly).

- `main` — stable/release branch.
- `develop` — integration branch; feature work branches off here.

**Do not push directly to `main` or `develop`.** Use a feature branch + PR, even as the owner:

```bash
git switch develop && git pull
git switch -c feature/<short-description>     # or fix/… , chore/… , docs/…
# …make focused commits…
git push -u origin feature/<short-description>
gh pr create --base develop --fill            # PR targets develop
```

After review + green CI, **squash-merge** the PR into `develop`. Promote to `main` by opening
a `develop → main` PR; tagging `vX.Y.Z` on `main` triggers a GitHub Release (see below).

**Commits**
- Only commit or push **when the human explicitly asks.** If you find yourself on `main`/`develop`,
  create a feature branch first.
- Small, focused commits. Imperative subject (≤ ~72 chars), blank line, then *why* in the body.
- For Claude-authored commits, end the message with:
  ```
  Co-Authored-By: Claude Opus 4.8 <noreply@anthropic.com>
  ```
- Never use `--no-verify`, force-push shared branches, or commit secrets/build artifacts.

## CI / Releases

- **CI** (`.github/workflows/ci.yml`) runs on push/PR to `main` and `develop` (`windows-latest`):
  restore → build (Release) → test → single-file publish → upload `OllamaGuard.exe` + `setup.ps1`.
- **Release** (`.github/workflows/release.yml`) runs on a `v*` tag: publishes the exe + `setup.ps1`
  to a GitHub Release with auto-generated notes.
- Keep CI green; if a workflow change is needed, update it in the same PR as the code it covers.
