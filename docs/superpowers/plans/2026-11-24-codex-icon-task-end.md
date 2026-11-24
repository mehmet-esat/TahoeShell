# Codex Icon and End Task Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give Codex a dedicated Dock icon and add a forceful per-application "Görevi sonlandır" command alongside graceful exit.

**Architecture:** Icon lookup gains a Codex-specific candidate so a built-in SVG wins over the executable's generic fallback while user PNG/ICO overrides still win. A small Core rule turns Dock window process IDs into a unique valid set; the host consumes that set with `Process.Kill()`.

**Tech Stack:** C# / .NET 10, xUnit, Windows process APIs.

**Spec:** `docs/superpowers/specs/2026-11-24-codex-icon-task-end-design.md`

## Global Constraints

- Preserve the existing `Çıkış` behavior (`WM_CLOSE`).
- Never kill processes not represented by the selected Dock application's windows.
- Add no dependencies.

## Review Focus

- Multiple windows owned by one process must generate one kill attempt.
- Invalid/zero process IDs must be ignored.
- The Codex-specific PNG/ICO/SVG candidates must precede the generic executable icon.

### Task 1: Testable Dock rules

**Files:**
- Modify: `src/TahoeShell.Core/Dock/DockRules.cs`
- Modify: `tests/TahoeShell.Core.Tests/DockTests.cs`

**Interfaces:**
- Produces: `DockProcessIds.UniqueValid(IEnumerable<uint>) : IReadOnlyList<uint>`.

- [x] **Step 1: Write failing tests** for `codex.exe` candidate ordering and de-duplicating/filtering process IDs.
- [x] **Step 2: Run** `dotnet test tests/TahoeShell.Core.Tests --filter DockTests` **and observe failure.**
- [x] **Step 3: Implement** the smallest candidate and process-ID rules in `DockRules.cs`.
- [x] **Step 4: Re-run** the filtered tests and observe success.

### Task 2: Dock menu action and asset

**Files:**
- Modify: `src/TahoeShell/Dock/DockController.cs`
- Modify: `src/TahoeShell/Dock/DockIcons.cs`

**Interfaces:**
- Consumes: `DockProcessIds.UniqueValid`.

- [x] **Step 1: Add** a dedicated Tahoe-styled Codex SVG to the existing built-in icon writer; user PNG/ICO overrides remain first.
- [x] **Step 2: Add** `Görevi sonlandır` after `Çıkış`; map selected windows to process IDs and kill only the resulting unique processes, logging individual failures.
- [x] **Step 3: Build** `src/TahoeShell/TahoeShell.csproj -c Release`.

### Task 3: Final verification

**Files:**
- Modify: `docs/superpowers/plans/2026-11-24-codex-icon-task-end.md`

- [x] **Step 1: Run** `dotnet test TahoeShell.slnx`.
- [x] **Step 2: Run** the Release build from Task 2 again after all edits.
- [x] **Step 3: Mark each verified plan step complete.**
