# Embedded Assembly Signing — Implementation Plan

Status: done
Slice tag: `embedded`
Delivery: Acceptance checks and a recorded diff review are required per slice. No commit or publication without explicit user authorization. Verified changes may be delivered without a commit; stage only explicit paths belonging to the work.

## Goal and Contract

This document owns the embedded-assembly extension proposed in this chat. It extends the signing and verification contract of [the original plan](NuGetStrongName-Plan.md); existing signing, verification, security, platform and distribution contracts remain applicable, including Windows and Linux acceptance. The English plan is authoritative; maintain the Chinese translation in the same change.

- Motivation: `NAudio.Lame` 2.1.0 (latest) ships one unsigned `lib/netstandard2.0/NAudio.Lame.dll` that references `LameDLLWrap` 2.0.0.0. That assembly is not a package entry: an x86 and an x64 copy are embedded in `NAudio.Lame.dll` as the manifest resources `NAudio.Lame.x86.LameDLLWrap.dll` and `NAudio.Lame.x64.LameDLLWrap.dll` and loaded at run time. Before this change, `sign-package` failed on the unresolved reference; with `--map-assembly LameDLLWrap` it produced a package that runs on .NET 10 but fails on .NET Framework 4.8 with "A strongly-named assembly is required (0x80131044)", because the embedded copies stay unsigned.
- An embedded manifest resource of a package assembly (the host) is an embedded assembly when it is a managed assembly and the host has an `AssemblyRef` with its name. That reference is what .NET Framework binds by strong name. An embedded assembly the host does not reference is only loaded from its bytes, so it stays byte-for-byte unchanged; packages that are already strong-named behave as before.
- Embedded assemblies are assets of their host's asset group, reported as `<host file>!<resource name>`, and follow every existing planner rule: unsigned ones are signed with the package key, strong-named ones are preserved, mixed-mode or ReadyToRun ones fail, and references resolve to them without `--map-assembly`.
- Signing an embedded assembly rewrites its host, which then embeds the signed bytes under the same resource name and attributes; a host that keeps a vendor token can only be rewritten with that vendor's key. An embedded assembly that cannot be signed fails its host.
- `verify-package` and the post-signing verification check embedded assemblies like any other asset.
- Out of scope: compressed resources (such as Costura's `.dll.compressed`), which are not recognized as assemblies; assemblies embedded in an embedded assembly (only one level is inspected); embedded assemblies the host loads without a static reference. No CLI option, report field, exit code or package identity changes.

Use the shared continue-plan skill to resume one slice or outstanding closeout at a time.

## Preflight Findings

Inspected on 2026-11-30, branch `main` at `965a02b` (tool version 0.2.0):

- `PackageVerifier.CollectAssets` takes assets only from package entries under `lib/`, `ref/` and `runtimes/*/lib/`; manifest resources were never inspected.
- `AssemblyRewriter` already reads and writes the whole module with Mono.Cecil, so replacing resource content needs no new dependency.
- `NAudio.Core` 2.1.0, the only dependency of `NAudio.Lame` 2.1.0, is already strong-named (token `e279aa5131008a41`).
- Both embedded `LameDLLWrap` copies are IL-only (the x86 one also has `Requires32Bit`), unsigned and reference only `netstandard`.
- A manual proof (sign the extracted copies through throwaway packages, re-embed them with a Cecil script, then sign the host with `--map-assembly LameDLLWrap`) ran on .NET Framework 4.8 x64 and x86 and on .NET 10, which established the approach before the tool change.
## Slices

| # | Outcome                                                                  | Status      | Depends on |
|---|--------------------------------------------------------------------------|-------------|------------|
| 1 | Referenced embedded assemblies are signed, re-embedded and verified      | done        | None       |

### Slice 1 — Sign Referenced Embedded Assemblies

- Scope: Read embedded manifest resources (`AssemblyInspector.ReadEmbeddedResources`); collect referenced embedded assemblies as assets with `Host` and `ResourceName` (`PackageVerifier.CollectAssets`, extracted under workspace-generated file names, never resource names); make the planner rewrite a host whose embedded assembly is signed and fail a host whose embedded assembly fails (`SigningPlanner`); rewrite embedded assemblies before their host and replace the host's resources with the rewritten bytes (`PackageCommands`, `AssemblyRewriter`); describe the behavior in README "What gets signed". Exclusions: see Goal and Contract.
- References: Goal and Contract; `src/NuGetStrongName.Tool/Inspection/AssemblyInspector.cs`, `src/NuGetStrongName.Tool/Processing/PackageVerifier.cs`, `src/NuGetStrongName.Tool/Processing/SigningPlanner.cs`, `src/NuGetStrongName.Tool/Processing/PackageCommands.cs`, `src/NuGetStrongName.Tool/Signing/AssemblyRewriter.cs`, `README.md`.
- Depends on: None.
- Acceptance:
    - Given an unsigned host that references `Wrap` and embeds two unsigned `Wrap` copies, an unreferenced assembly and a text resource, When `sign-package` runs without `--map-assembly`, Then the host and both copies have a valid signature with the package token, the host's `Wrap` reference carries that token, the report lists each copy as `signed`, the other resources are byte-identical, and `verify-package --public-key-token` passes.
    - Given a vendor-signed host whose referenced embedded assembly is unsigned, When `verify-package` runs, Then it fails and names `<host>!<resource>` as not strong-named, and does not name unreferenced embedded assemblies.
    - Given a strong-named host whose embedded assemblies are all unreferenced, When `sign-package` runs without a key, Then the status is `already-strong-named`.
    - Given `NAudio.Lame` 2.1.0 from nuget.org, When it is signed without `--map-assembly`, Then the package verifies, and a strong-named consumer encodes an MP3 with it on .NET Framework 4.8 x64 and x86 and on .NET 10.
    - Given the change, When the unit suite runs for both tool TFMs on Windows and Linux, Then it passes.
- Decisions: 2026-11-30: Only embedded assemblies the host references by name are handled, so a vendor-signed package whose embedded assemblies are only loaded from bytes is not suddenly reported as broken or made to need the vendor key. The entry path `<host entry>!<resource name>` keeps embedded assets distinct from package entries in reports and findings. Embedded content is written to GUID-named files, because resource names come from untrusted packages. Embedded assets resolve through the existing lookup, so the host reference is rewritten without `--map-assembly`; both copies of the same name end with one token, which the existing same-name rule checks. The planner forces a preserved host to `Resign` before the existing vendor-key check, so the vendor-key rule applies to hosts unchanged. Tests were written first: the two feature tests failed before the change (unresolved `Wrap` reference; `verify-package` passing an unsigned embedded copy) and the third passed as a regression guard.
- Verification (2026-11-30, Windows 11 Enterprise 10.0.26300 x64, SDK 11.0.100, runtimes 10.0.15 and 11.0.0, .NET Framework 4.8): `dotnet test tests/NuGetStrongName.Tool.Tests` 85 passed, 0 failed, 0 skipped on net10.0 and on net11.0 (82 existing plus the 3 tests in `EmbeddedAssemblyTests`). `dotnet run --project src/NuGetStrongName.Tool -f net10.0 -- sign-package --package-id NAudio.Lame --version 2.1.0 --key-file Key/NuGetStrongName.snk --output <feed> --output-version 2.1.0-signed`: `signed`, the host and both embedded copies `signed`, `LameDLLWrap, Version=2.0.0.0 -> 43203feb910a45dc` rewritten, the only warning the removed `.signature.p7s`; `verify-package --public-key-token 43203feb910a45dc` on the output: `verified`, no warnings. A strong-named console app (key `Key/NuGetStrongName.snk`, `PackageReference NAudio.Lame 2.1.0-signed` from that feed, isolated `RestorePackagesPath`) encoded one second of 440 Hz mono 16-bit PCM to a 6271-byte MP3 with `LameMP3FileWriter` and reported `NAudio.Lame` token `43203feb910a45dc` on .NET Framework 4.8.10008.0 built as x64, the same built as x86, and .NET 10.0.15. Linux (2026-12-01, the user's remote Ubuntu 22.04.4 x64 host over SSH, kernel 5.15.0-119; SDK 11.0.100 and runtimes 8.0.34, 10.0.15 and 11.0.0 under `/root/nsn-compat/dotnet`, with `DOTNET_ROOT`, `PATH`, `NUGET_PACKAGES` and `DOTNET_MULTILEVEL_LOOKUP=0` pointing there; the working tree's tracked, staged and untracked non-ignored files copied as a tarball): `dotnet test tests/NuGetStrongName.Tool.Tests -c Release` 84 passed, 0 failed, 1 skipped on net10.0 and on net11.0; the skipped test is the Windows-only `Verifier_matches_sn_exe_on_windows`. Diff review (by the author, not independent): 8 files, 261 insertions and 17 deletions; no CLI option, report field, exit-code or package-identity change.
- Resume: None; the slice is done.
- Carry-over: The tool version is still 0.2.0; a release with this feature needs a version bump. Compressed embedded resources and nested embedding need separate scope if a real package requires them.

## Completion Evidence

2026-11-30: Slice 1 implemented and verified on Windows (see Slice 1 Verification). 2026-12-01: Linux acceptance passed on both tool TFMs; every acceptance item is met, and with the user's authorization the implementation, tests, README and both plan translations were committed together, so the slice and the plan are `done`. Remaining work: the version bump and the scope listed under Carry-over. Each slice must record actual checks, review findings, unavailable prerequisites and remaining work in both translations before its status changes to `done`.
