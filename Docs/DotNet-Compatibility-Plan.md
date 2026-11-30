# .NET Compatibility — Implementation Plan

Status: pending
Slice tag: `compat`
Delivery: Acceptance checks and a recorded diff review are required per slice. No commit or publication without explicit user authorization. Verified changes may be delivered without a commit; stage only explicit paths belonging to the work.

## Goal and Contract

This document owns the compatibility extension proposed in this chat. It extends the initial `net11.0` requirement in [the original plan](NuGetStrongName-Plan.md); existing signing, verification, security and distribution contracts remain applicable. The English plan is authoritative; maintain the Chinese translation in the same change.

- Ship one framework-dependent .NET tool package targeting `net10.0;net11.0`, usable on Windows and Linux with either supported runtime. Keep the .NET 11 build SDK in `global.json`; building the tool and running it have separate requirements.
- Do not add tool runtime targets for .NET Framework, .NET Standard, .NET 8/9 or earlier releases. No self-contained distribution or automatic major-version roll-forward is required.
- Independently validate input assemblies compiled for `net462`, `net472`, `net48`, `netstandard2.0`, `netstandard2.1`, `net8.0`, `net10.0` and `net11.0`. These are representative tested targets, not an exhaustive whitelist or a promise that every binary format works.
- Processing `net8.0` input does not require running the tool on .NET 8. Existing mixed-mode, ReadyToRun and PDB limitations remain.
- Preserve CLI arguments, JSON reports, exit codes, package identity and the tool's own strong-name identity.

Use the shared continue-plan skill to resume one slice or outstanding closeout at a time. This request authorizes planning only.

## Preflight Findings

Inspected on 2026-11-26, branch `main`:

- Tool and test projects currently target `net11.0`; SDK is pinned to `11.0.100`.
- Dependencies are centrally pinned. Assess their actual target assets before changing versions; preserve the explicit cryptography vulnerability mitigation.
- Existing `FixtureAssembly` emits assemblies through Cecil. A TFM directory name alone does not establish compiler/runtime compatibility.
- README documents Windows/Linux, .NET 11 installation, local Release checks and GitHub Release packaging. There is no `.github/workflows` directory; adding hosted CI is outside this plan.
- `src/NuGetStrongName.Tool/StringExtensions.cs` already has a staged user change. Preserve it and inspect current state again when implementation begins.
- No build, test, pack or compatibility acceptance was run for this planning change.

## Slices

| # | Outcome                                                         | Status  | Depends on |
|---|-----------------------------------------------------------------|---------|------------|
| 1 | Tool and tests build and execute on .NET 10 and 11              | pending | None       |
| 2 | Real compiled inputs pass the compatibility matrix              | pending | 1          |
| 3 | Packed tool passes isolated installation and release acceptance | pending | 1, 2       |

### Slice 1 — Dual Runtime Targets

- Scope: Multi-target the tool and test projects; fix only proven .NET 10 API/dependency incompatibilities. Keep shared source and SDK pin unless evidence requires a separately recorded decision. Update development build/test instructions.
- References: Goal and Contract; `src/NuGetStrongName.Tool/NuGetStrongName.Tool.csproj`, `tests/NuGetStrongName.Tool.Tests/NuGetStrongName.Tool.Tests.csproj`, `Directory.Packages.props`, `Directory.Build.props`, `global.json`.
- Depends on: None.
- Acceptance: Given the pinned SDK and .NET 10/11 runtimes, When the Release suite runs separately for each TFM on Windows and Linux, Then both pass without changing CLI contracts or tool signing identity.
- Verification: `dotnet --info`; `dotnet --list-runtimes`; `dotnet test NuGetStrongName.slnx -c Release -f net10.0`; repeat with `-f net11.0`. Inspect restore compatibility warnings and verify both tool assemblies' public key tokens. Record OS, SDK/runtime versions and results.
- Decisions: Keep dependency pins unless incompatible; do not remove the security pin to make restore pass. SDK installation is a prerequisite, not evidence of runtime availability.
- Resume: Inspect current diffs and dependency assets, then add targets and run the matrix. Missing environments remain unverified, not passed.
- Carry-over: Installation behavior is accepted in slice 3.

### Slice 2 — Compiled Assembly Compatibility

- Scope: Add a small reproducible compiler-built fixture package and consumer checks for the eight input targets above. Use a pair of assemblies with an executable cross-assembly call, so reference repair is exercised. Use reference-assembly packages for .NET Framework compilation where suitable. Keep existing generated fixtures for focused unit tests.
- References: Goal and Contract; existing test fixtures and original plan acceptance requirements.
- Depends on: 1.
- Acceptance: Given the unsigned fixture package, When either tool runtime signs and verifies it, Then every target group has valid signatures, repaired internal references, unchanged assembly versions, and preserved unrelated package contents. A strong-named consumer compiles against the resulting package with CS8002 treated as an error.
- Execution matrix: Run Framework consumers on Windows with a compatible installed .NET Framework runtime; record that net462/net472 execution on a newer in-place Framework runtime is not a test of the original runtime. Run modern consumers on their matching runtimes on Windows and Linux. Exercise netstandard2.0 via net48 and net10.0 consumers, and netstandard2.1 via net10.0. No standalone .NET Standard execution exists. Installing .NET 8 for the net8.0 consumer is a test prerequisite only.
- Verification: Process all eight input targets under both tool TFMs on both OSes. Check signatures independently with `sn -vf` on Windows for rewritten implementation assemblies, plus actual consumer calls. Record exact commands and versions; a Cecil-generated DLL merely placed under a TFM path does not satisfy this slice. Keep generated keys, packages and build output out of source control.
- Decisions: Do not multiply every existing edge case across every TFM; retain focused unit coverage and use this matrix for compiler/consumer interoperability. Do not claim AOT, trimming or additional binary-format support.
- Resume: Inspect existing test support and choose the smallest reproducible fixture build/run harness, then record concrete commands here.
- Carry-over: Reuse this fixture package for installed-tool checks in slice 3.

### Slice 3 — Installation and Documentation Acceptance

- Scope: Pack a single multi-target tool nupkg, validate isolated installation/runtime selection, and update README requirements, tested input targets, build commands and release checklist. Update any existing consumer skill/instructions only if they contain the superseded runtime requirement.
- References: Goal and Contract; README installation and release sections; original QuickBooks regression.
- Depends on: 1, 2.
- Acceptance: Given isolated SDK/runtime environments on Windows and Linux, When users install the same package using the .NET 10 SDK with only the .NET 10 runtime available, or the .NET 11 SDK with only the .NET 11 runtime available, Then installation, `--help`, `--version`, signing and verification succeed. Also check an environment with both runtimes and record selected TFM/runtime. SDK-provided runtimes count when checking isolation.
- Verification: Pack with `dotnet pack src/NuGetStrongName.Tool/NuGetStrongName.Tool.csproj -c Release -o artifacts`; inspect both `tools/net10.0/any` and `tools/net11.0/any` payloads and tool settings. Install with a temporary `--tool-path` and local feed using the exact packed version, outside the checkout so `global.json` does not interfere. Use clean containers/VMs or isolated SDK roots; merely passing `--framework` on a machine with both runtimes does not prove runtime isolation. Run slice 2 fixtures through installed commands and repeat the existing QuickBooks acceptance under both tool runtimes on both OSes. Verify no private key is packed, tool identity is stable and existing package-content checks still pass.
- Decisions: Publish no release, tag or package as part of acceptance. If SDK/package TFM selection fails, record the observed behavior and revise the design explicitly rather than silently requiring major roll-forward.
- Resume: Finish slices 1/2, prepare isolated environments, then record exact install and acceptance commands/results and review the final diff.
- Carry-over: Future runtime targets and hosted CI require separate scope. Document tested targets without implying unsupported inputs are automatically rejected.

## Completion Evidence

Pending. Each slice must record actual checks, review findings, unavailable prerequisites and remaining work in both translations before its status changes to `done`.
