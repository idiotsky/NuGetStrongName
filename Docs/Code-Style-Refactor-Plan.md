# Code Style Refactor — Implementation Plan

Status: in progress
Slice tag: `code-style`
Delivery: Acceptance checks and a recorded diff review are required per slice. No commit or publication without explicit user authorization. Verified changes may be delivered without a commit; stage only explicit paths belonging to the work.

## Goal and Contract

This document owns the refactor that brings existing C# code in line with the conventions in `AGENTS.md` and `.editorconfig` added in `a659a1e`, and then lets the build enforce them. The English plan is authoritative; maintain the Chinese translation in the same change.

- Locals use an explicit type and target-typed `new` (`List<string> names = new();`), never `var`. After the code is converted, IDE0008 and IDE0090 move from `suggestion` to `warning` in `.editorconfig`, so with `EnforceCodeStyleInBuild` and `TreatWarningsAsErrors` a violation fails the build.
- Every line of every tracked `.cs` file, comments and string literals included, is at most 120 characters. Because Roslyn has no line-length analyzer, a unit test checks it.
- Pure refactor: no behavior, CLI option, report field, exit code, package identity or public API changes. Every existing test passes unchanged, and the compatibility harness still passes.
- Scope: every tracked `.cs` file — `src/`, `tests/NuGetStrongName.Tool.Tests/` and `tests/Compatibility/` (the file-based `run.cs`, the consumer and the fixture projects, which inherit `Directory.Build.props` and `.editorconfig`). Out of scope: other style rules, renames beyond what a converted line needs, and generated files under `bin/` and `obj/`.

Use the shared continue-plan skill to resume one slice or outstanding closeout at a time.

## Preflight Findings

Inspected on 2026-12-01, branch `main` at `dd3845f` (tool version 0.3.0):

- With IDE0008 and IDE0090 temporarily set to `warning` and `TreatWarningsAsErrors=false`, `dotnet build NuGetStrongName.slnx -c Release --no-incremental` reports 123 distinct IDE0008 locations in 18 files and no IDE0090. Most are in `tests/NuGetStrongName.Tool.Tests/Fixtures/FixtureAssembly.cs` (36), `src/NuGetStrongName.Tool/Signing/AssemblyRewriter.cs` (11), `src/NuGetStrongName.Tool/Packaging/PackageArchive.cs` (11) and `src/NuGetStrongName.Tool/Processing/PackageCommands.cs` (10). They include 26 `using var` and 2 `out var` declarations.
- `tests/Compatibility` is not part of `NuGetStrongName.slnx`, so that count excludes it; `run.cs` has 11 lines with `var` and `Consumer/Program.cs` has 1.
- 50 lines in 14 tracked `.cs` files are over 120 characters: 25 in `tests/Compatibility/run.cs`, 5 in `tests/NuGetStrongName.Tool.Tests/Fixtures/FixturePackage.cs`, 3 in `src/NuGetStrongName.Tool/Packaging/PackageArchive.cs`, and 1 or 2 in each of the other 11 files.
- Naming rules (IDE1006) are already enforced in the build and the code has no violations.
- `.editorconfig` sets `max_line_length = 120` for the IDE only; replacing `var` with an explicit type can lengthen a line, so wrapping has to come after the type conversion.

## Slices

| # | Outcome                                                                      | Status      | Depends on |
|---|------------------------------------------------------------------------------|-------------|------------|
| 1 | Explicit types and target-typed `new` everywhere, enforced by the build      | done        | None       |
| 2 | Every C# line is at most 120 characters, enforced by a unit test             | pending     | Slice 1    |

### Slice 1 — Explicit Types and Target-Typed New

- Scope: Replace every `var` with the explicit type, using target-typed `new` where the type is written on the left, including `using var` and `out var`. Start with `dotnet format style --diagnostics IDE0008 IDE0090` (with both rules temporarily at `warning`), then review every change by hand: keep type names readable (no fully qualified names the file's `using` directives already cover), and keep each changed line within 120 characters where the original was. Convert `tests/Compatibility` the same way and check it builds. Then set `dotnet_diagnostic.IDE0008.severity` and `dotnet_diagnostic.IDE0090.severity` to `warning` in `.editorconfig`, update its comment, and change the `AGENTS.md` bullet to say the build enforces the rule.
- References: Goal and Contract; `.editorconfig`, `AGENTS.md`, every tracked `.cs` file listed in Preflight Findings.
- Depends on: None.
- Acceptance:
    - Given the refactored tree, When `dotnet build NuGetStrongName.slnx -c Release --no-incremental` runs, Then it succeeds with IDE0008 and IDE0090 at `warning`.
    - Given a temporary file with `var x = new T()`, `T x = new T()` and a field `= new T()`, When the tool project builds, Then each is reported as IDE0008 or IDE0090 and fails the build; the probe file is deleted afterward.
    - Given the change, When `dotnet test tests/NuGetStrongName.Tool.Tests -c Release` runs for net10.0 and net11.0 on Windows and Linux, Then all existing tests pass without edits to their assertions.
    - Given the change, When `dotnet run tests/Compatibility/run.cs` runs on Windows, Then it passes as before.
    - Given the diff, When it is reviewed, Then every hunk only changes declarations (`var` to a type, `new T(...)` to `new(...)`) or the wrapping of the changed line.
- Decisions: 2026-12-01: The rule was added at `suggestion` level first so the build stays green; this slice raises it once no violation is left. `dotnet format` is only a starting point because its explicit types may be fully qualified or long. 2026-12-01: `dotnet format` moved the `{` of multi-line object initializers to the statement indent and left the body in place; the existing layout puts `{` under `new` with the body four columns further in, so each such block is shifted by the distance `new` moved, and an entry pushed past 120 characters is wrapped after `=`. The `AsyncLazy` lambda in `PackageDownloader` keeps its original layout with only the declaration changed. An `out` declaration of a reference type gets `?` (`Dictionary<...>? enumTypes`), matching what `var` inferred, because the non-nullable form reports CS8600. Locals assigned a literal or a cast (`int i = 0`, `byte[] x = (byte[])y`) are converted too, since IDE0008 reports them.
- Verification: 2026-12-01, Windows 11, SDK 11.0.100, on `dd3845f` plus this change. Re-measured before the change: 123 IDE0008 locations, 0 IDE0090, matching Preflight Findings. After it: `dotnet build NuGetStrongName.slnx -c Release --no-incremental` with IDE0008 and IDE0090 at `warning` succeeded, 0 warnings and 0 errors. Probe `src/NuGetStrongName.Tool/StyleProbe.cs` with a field `= new List<string>()`, `var a = new List<int>()` and `List<int> b = new List<int>()`: `dotnet build src/NuGetStrongName.Tool -c Release -f net10.0` failed with 3 errors, IDE0090 at 5,45 and 10,23 and IDE0008 at 9,9; the probe was deleted. `dotnet test tests/NuGetStrongName.Tool.Tests -c Release`: 87 passed, 0 failed, 0 skipped on net10.0 and on net11.0. `dotnet run tests/Compatibility/run.cs`: `COMPAT OK (net10.0, net11.0; Framework consumers run)`, exit 0. No `var` is left in tracked `.cs` files. Diff review (by the author, not independent): 20 `.cs` files plus `.editorconfig` and `AGENTS.md`; every hunk changes a declaration, re-indents the initializer block of a changed declaration, or wraps a changed line (`AssemblyRewriter` `TryGetValue` conditions, `FixtureAssembly.WriteEnumAssembly`, the `EmbeddedAssemblyTests` resource entry); no test assertion changed. No changed line is over 120 characters except `run.cs` line 241, which was over before (145) and is now 140; Slice 2 wraps it. Linux (2026-12-01, the user's remote Ubuntu 22.04 x64 host over SSH, kernel 5.15.0-119; SDK 11.0.100 and runtimes 10.0.15 and 11.0.0 under `/root/nsn-compat/dotnet`, with `DOTNET_ROOT`, `PATH`, `NUGET_PACKAGES` and `DOTNET_MULTILEVEL_LOOKUP=0` pointing there; `git archive` of `d93e3cb` copied to `/root/nsn-compat/repo-codestyle`): `dotnet test tests/NuGetStrongName.Tool.Tests -c Release` built with the style rules at `warning` and passed 86, failed 0, skipped 1 (`Verifier_matches_sn_exe_on_windows`, Windows-only) on net10.0 and on net11.0.
- Resume: None.
- Carry-over: Lines that grew past 120 characters are fixed in Slice 2 if not in this slice.

### Slice 2 — 120-Character Lines

- Scope: Wrap every line over 120 characters in tracked `.cs` files, following the surrounding style (multi-line `<summary>` for long doc comments, `$""` pieces held in a local rather than `+` concatenation for long strings, one argument group per line for long calls). Add a unit test in `tests/NuGetStrongName.Tool.Tests` that finds the repository root (the directory holding `NuGetStrongName.slnx`), reads every `.cs` file under `src/` and `tests/` except those in `bin/` and `obj/` directories, and fails with `path:line (length)` for every line over 120 characters. Update the `AGENTS.md` bullet and the `.editorconfig` comment to name that test as the check.
- References: Goal and Contract; `AGENTS.md`, `.editorconfig`, the files listed in Preflight Findings.
- Depends on: Slice 1, whose explicit types can lengthen lines.
- Acceptance:
    - Given the refactored tree, When the new test runs, Then it passes; Given a `.cs` line under `src/` temporarily made 121 characters long, When it runs again, Then it fails and names that file and line.
    - Given the change, When the unit suite runs for net10.0 and net11.0 on Windows and Linux and the compatibility harness runs on Windows, Then they pass.
    - Given the diff, When it is reviewed, Then every hunk only re-wraps lines; the text of comments and the value of strings are unchanged.
- Decisions: 2026-12-01: A unit test enforces line length because neither Roslyn nor `.editorconfig` fails a build on it, and this rule has already been missed once. The test walks `src/` and `tests/` instead of calling `git ls-files`, because Linux acceptance copies the working tree without `.git`; skipping `bin/` and `obj/` keeps generated code out, and not walking `artifacts/` keeps out the repository copy stored there.
- Verification: Not started.
- Resume: Start after Slice 1 is done; write the line-length test first and confirm it fails on the current tree.
- Carry-over: None.

## Completion Evidence

2026-12-01: Slice 1 implemented and verified on Windows (see Slice 1 Verification); with the user's authorization, the change and both plan translations were committed while Linux acceptance is outstanding, so the slice stayed `in progress`. 2026-12-01: Slice 1 Linux acceptance passed on both tool TFMs; every acceptance item is met, so Slice 1 is `done`. Slice 2 is next. Each slice must record actual checks, review findings, unavailable prerequisites and remaining work in both translations before its status changes to `done`.
