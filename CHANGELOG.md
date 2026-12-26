# Changelog

All notable changes to CheatEngine.SDK are documented in this file. The format
follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions
follow [Semantic Versioning](https://semver.org/).

Versions 0.1.0 to 0.2.1 were published under the former `CESDK` package ID before this file existed. Version 1.0.0 is a
rewrite published as `CheatEngine.SDK`; it is neither source nor binary compatible with them. Read the breaking changes
under [1.0.0](#100---2026-09-20) before upgrading.

## [Unreleased]

## [3.1.0] - 2026-12-26

Upgrade the existing `CheatEngine.SDK` reference to 3.1.0. Both .NET 11 and .NET 10 remain supported.
Client 2.1 requires SDK 3.1 or later in the 3.x line. SDK 3.0 plugins keep their lifecycle signatures.

### Added

- `LuaRuntimeOperation.TryExecuteChunk` restores the stack and returns a managed Lua error message.
  Existing `LuaState.TryExecute` calls continue to work when callers need results on the stack.
- Read global structure definitions with `StructureCatalog.TryGetStructures` and page through their fields with
  `TryReadElements`. Both calls copy metadata on the enabled plugin's main thread. They leave the supplied buffer
  unchanged on failure. See the [usage example](src/CheatEngine.SDK.Engine/README.md#inspect-a-structure).
- Classify a complete host file version against the minimum SDK reference (7.7.0.10621) and newest observed reference
  (7.7.3.10978) with `CheatEngineVersion.ClassifyHostVersion` or `RuntimeInfo.HostVersionRelation`. Other builds remain
  unverified by this comparison; the existing exact-binary qualification and runtime capability checks are unchanged.

### Fixed

- Treat a host file-version response with a missing packed version and a non-nil second value as malformed, rather than
  silently accepting it as an unknown host version. A legitimately unreadable version resource still reports no value.

### Qualification

- All 4,401 Release tests passed with the 3.1.0 rehearsal package, including .NET 10 and .NET 11 consumers.
  The published package is built and tested separately by the release workflow.
- On CE 7.7.3.10978 x64, the [two-field fixture](tests/CheatEngine.SDK.LivePlugin/README.md#verify-structure-inspection)
  verified field paging and cleanup in offline Windows Sandbox on .NET 11.0.1 and 10.0.15.
- Seven .NET 11 lifecycle checks on private host copies covered fault recovery, a nested disable request,
  plugin names, two SDK 3 plugins, and SDK 1.0.0 alongside SDK 3.1.0 in both load orders.
  The harness checked settings restoration and installation integrity. Use ASCII plugin names for exact display.

### Qualification waivers

These release-only limits apply on 2026-12-26. Unavailable checks remain unverified.

- Q02, Q03, Q05–Q10 and Q40: CE 7.7.0.10621 was unavailable. The observed 7.7.3 host reported
  an exports size of 48. A separate version-record query was not observed.
- Q04: the second bootstrap argument was 6. Its meaning and the record's allocation capacity are unknown.
  The final lifecycle checks excluded the optional tail probe.
- Q06: the fixture supports factory and enable failures. A dedicated `BeginFailedEnableRollback`
  injection has managed coverage only.
- Q41: standalone Native AOT is tested. Loading a classic Native AOT plugin through CE is unsupported.

## [3.0.0] - 2026-12-13

### Upgrading a plugin

- **NuGet consumers** can keep their package IDs, namespaces and existing `net10.0` projects. The SDK includes
  runtime assemblies for both .NET 10 and .NET 11.
- **SDK 3.0 breaks source and binary compatibility** for plugins derived from `CheatEnginePlugin`.
  Add a `PluginContext context` parameter to both `OnEnable` and `OnDisable`, then rebuild your plugin.
  See the [migration guide](https://github.com/CheatEngineNet/CheatEngine.SDK/blob/main/MIGRATION.md)
  for before and after examples, including Lua ownership. Client users should upgrade to Client 2.0 together with SDK 3.
- **New plugins** default to .NET 11 in the examples. Before targeting `net11.0`, check the host's
  `ce.runtimeconfig.json` and the [x64 runtime requirements](https://github.com/CheatEngineNet/CheatEngine.SDK/blob/main/README.md#requirements).
  A host configured for .NET 10 needs a `net10.0` plugin. Changing the host affects every managed plugin it loads.

### Updating a source checkout

All C# product projects now live directly under `src/`. Replace the `analyzers/` and `source-generators/` prefixes
in project references with `src/`. Keep `analyzers/docs/` links and NuGet analyzer asset paths unchanged.

1. Change `libs/` to `src/` in direct project references, solution filters and build scripts. For example,
   `libs/CheatEngine.SDK.Engine/CheatEngine.SDK.Engine.csproj` becomes
   [`src/CheatEngine.SDK.Engine/CheatEngine.SDK.Engine.csproj`](https://github.com/CheatEngineNet/CheatEngine.SDK/blob/main/src/CheatEngine.SDK.Engine/CheatEngine.SDK.Engine.csproj).
2. Replace links to `exemples/` with [`samples/`](https://github.com/CheatEngineNet/CheatEngine.SDK/blob/main/samples/README.md).
   If a script lists source files individually, use `PluginDescriptorOfT.cs` and `LuaCallbackOfT.cs` for the generic implementations.
3. Use SDK `11.0.101` from `global.json` and run `dotnet restore CheatEngine.SDK.slnx --locked-mode` at the
   repository root. This build pin does not change the target framework of a consuming project.

### Added

- Read record metadata, grouping, offsets, child counts, attachment metadata and `MemoryRecordDiagnostics`.
  Use `TryReadScript` to distinguish a missing script from an unsuccessful read. Existing getters remain available.
- Save and list comparisons on an owned scan session. CE reserves `FIRST`, `TMP` and `UNDO`. A saved comparison
  becomes available once CE confirms it can reopen the copy. Sample progress while running and read the summary
  after completion.
- Use `InspectionDetails` and `InstructionDetails` for symbol readiness, registered names, module classification,
  debugger state, supplied-byte previews, headers, decoded instructions and estimated function ranges.
  A preview fails if the decoded bytes differ from your input. A null `DecodedInstruction.Prefix` means the
  host omitted this field.
- `LocalDebuggerSession` starts, observes and releases a local Windows debugger session. `HostSubscription`
  owns repeating timers, shortcuts and record notifications. Dispose these owners on the host thread.
  See the [usage guide](src/CheatEngine.SDK.Engine/README.md#records-and-table-attachments).
- `InstructionComments` reads, edits and clears user annotations in Memory View. A failed edit reports whether
  the setter was attempted. Check the current selection and text before retrying an uncertain edit.
- `HostDiagnostics` reads debugger status, a bounded list of existing breakpoint addresses, the reported speed
  factor and DBVM initialization status. These calls are explicit and leave normal runtime probes unchanged.
  See [disassembler comments and host diagnostics](src/CheatEngine.SDK.Engine/README.md#disassembler-comments-and-host-diagnostics).

### Changed

- `CheatEnginePlugin.OnEnable()` and `OnDisable()` are now `OnEnable(PluginContext context)` and
  `OnDisable(PluginContext context)`. The host supplies the same activation context at shutdown, with the
  stopping token already cancelled. Finish host cleanup before returning from `OnDisable`.
- Both `Address.TryParse` span overloads now share hexadecimal and overflow checks. They still trim only
  ASCII whitespace and return a zero address on failure.
- Analyzer projects use the release documents registered by the analyzer package, avoiding duplicate inputs.

### Qualification

- On 2026-12-13, plugins built from the 3.0.0 rehearsal package ran on a private copy of Cheat Engine
  7.7.3.10978 x64 using .NET 11. The host reported an exports-table size of 48 and a raw second bootstrap
  argument of 6. The plugin with a non-ASCII name loaded, but the host displayed some characters as
  question marks. Use ASCII if the name must display exactly.
- The probes recovered from factory, enable and disable failures. A callback held across disable could no
  longer run. The host refused a disable request during an active Lua call and allowed it after the call returned.
- Two SDK 3 plugins retained independent callbacks across disable and re-enable. The same check passed with
  SDK 1.0.0 and SDK 3.0.0 in both load orders. The harness verified restoration of settings and the installation.
- All 4,368 Release tests passed with no skips. The rehearsal package contains both .NET 10 and .NET 11 assemblies.

### Qualification waivers

The maintainer approved these release-only waivers on 2026-12-13 for unavailable checks.

- Q02, Q03, Q05–Q10 and Q40: the minimum 7.7.0.10621 host was unavailable. The 7.7.3 results above
  cover the installed build only. Its separate version-record query was not observable in this run.
- Q04: the host supplied the raw integer above. Its meaning remains unverified. The optional record-tail
  canary requires separate operator authorization and was not used.
- Q06: the live probe supports factory and enable failures. A dedicated `BeginFailedEnableRollback`
  injection is unavailable in this release's host fixture and has managed coverage only.
- Q41: standalone Native AOT is covered by package tests. Loading a classic Native AOT plugin through
  Cheat Engine is unsupported.

## [2.0.2] - 2026-12-10

### Security

- Pin repository builds to .NET SDK 10.0.405 and refresh the runtime and Native AOT tool locks to 10.0.16.

### Added

- Add protected `RuntimeHostOperations.TryGetCheatEngineProductName` for the copied, non-blank product name reported
  by CE's documented `getCEName()` global, with distinct absent, nil, invalid and Lua-failure outcomes.
- Add protected `CheatEnginePlugin.BeginFailedEnableRollback()` so an `OnEnable` failure handler can close
  general dispatch admission and signal shutdown before releasing resources that need the attached runtime.

### Fixed

- Permit bounded inline main-thread cleanup during lifecycle callbacks while keeping worker admission closed.
- Refuse failed-enable rollback from nested `MainThread.Invoke` work before changing shutdown state, avoiding a
  self-deadlock while draining the caller's admission lease. Both action and function overloads have fixture coverage.

### Deployment

- Record Cheat Engine 7.7.0.10621 and 7.7.3.10978 as the minimum and newest x64 managed-host qualification targets.
  Runtime support depends on the ABI and Lua capabilities available on the host. Enable the managed entry point on
  the SDK live sample so it can load through `hostfxr`.

### Qualification

- On the exact Cheat Engine 7.7.3.10978 x64 managed host, plugins built from the local 2.0.2 rehearsal package loaded,
  answered Lua callbacks and shut down cleanly. The host reported an exports-table size of 48 and a raw second
  bootstrap argument of 6.
- Live checks observed recovery from factory, enable and disable failures. Legacy Lua globals retained after failed
  enable rejected calls as expired. A callback held across disable was released. A disable request during an
  admitted Lua operation was refused, and a subsequent disable and re-enable succeeded.
- Same-version plugins and the 1.0.0 and 2.0.2 combination retained independent callbacks and load contexts during
  disable and re-enable. The mixed-version check passed in both load orders.

### Qualification waivers

The maintainer approved the following release-only exceptions on 2026-12-10. The live results above apply to
Cheat Engine 7.7.3.10978 and the local rehearsal package.

- Q02, Q03, Q05–Q10 and Q40: the 7.7.0.10621 minimum host was unavailable for this release. On 7.7.3 the
  host's separate version-record query was unobserved, and the non-ASCII plugin label lost characters in the UI.
- Q04: the bootstrap integer was recorded without assigning it a meaning. The optional record-tail canary was omitted.
- Q06: the explicit `BeginFailedEnableRollback` fault path has managed fixture coverage. The separate exact-host
  rollback fixture was built and remains unrun.
- Q41: standalone Native AOT packing and execution were exercised. Native AOT as a classic Cheat Engine plugin
  remains unsupported.

## [2.0.1] - 2026-10-16

Patch release for the 2.0 line. The public API and native ABI are unchanged from 2.0.0.

### Security

- Pin repository builds to .NET SDK 10.0.402, which selects the patched .NET 10.0.13 runtime and Native AOT packs.
- Pin the Roslyn test tooling's transitive `System.Security.Cryptography.Pkcs` dependency to 9.0.21.
- Add FsCheck generated-input checks for the Engine API spec parser, and document accepted Scorecard findings and
  the required `CI / Gate` rule for `main`.

### Fixed

- Bound protected-operation catalogue JSON nesting to 64 containers and preserve exact diagnostic locations for
  CR-only files and Unicode line separators. Generated parser, numeric/string conversion and native operation tests
  exercise the relevant input contracts.
- Make the Native AOT validation tool refuse out-of-range PE export addresses as malformed data instead of throwing
  an arithmetic overflow; generated byte-input tests cover the reader without loading the images.
- Keep Engine API spec diagnostics within the source line when a contract field has an empty value.
- Lua operation admission rejects a host-provided state with a negative stack top and checks that runtime stamp
  verification preserves that top. Refusal releases the operation admission without resetting or retrying the state.
  These guards contain invalid provider state; they do not establish the cause or resolution of a live host failure.

### Qualification waivers

This release carries managed and native-fixture evidence (C1/C2), with no new exact-host or multi-plugin
qualification (C3/C4). The following release-gate scenarios remain limited to the evidence described in the repository:

- Q02: bootstrap initialization has managed and host-emulator checks; the exact Cheat Engine loader is not requalified.
- Q03: exports-table validation has managed checks; the exact host's version/table-size handshake is not requalified.
- Q04: the second bootstrap integer is recorded as a raw observation; no new exact-host meaning is asserted.
- Q05: plugin identity and lifecycle epochs have managed checks; exact-host behavior, including non-ASCII names,
  is not requalified.
- Q06: startup-failure cleanup has managed checks; exact-host failure recovery is not requalified.
- Q07: lifecycle reentrancy has managed checks; an exact-host disable during active work is not requalified.
- Q08: disable-failure cleanup has managed checks; exact-host cleanup under injected faults is not requalified.
- Q09: native hostfxr emulator results are C2 evidence; shared-state isolation under Cheat Engine is not established.
- Q10: exact-host multi-plugin coexistence and teardown remain unqualified.
- Q40: clean package-consumer checks are C1/C2 evidence; the exact-host deployment path is not requalified.
- Q41: Native AOT publish/export probes are C0/C2 evidence; a Native AOT library remains unsupported as a classic
  Cheat Engine plugin.

## [2.0.0] - 2026-09-24

Every pack is validated against the published 1.0.0 package, and each intentional break is declared in
`src/CheatEngine.SDK/CompatibilitySuppressions.xml` and marked **Breaking** below.

### Added

- The package embeds an SPDX 2.2 software bill of materials at `_manifest/spdx_2.2/manifest.spdx.json`, and its nuspec
  keeps the repository URL and commit.
- A security policy with private vulnerability reporting, and a compatibility issue form that captures the exact
  package, bridge, Cheat Engine and runtime tuple.
- `LuaOptional<T>` lets a generated Lua or Engine API binding distinguish an omitted trailing argument (`LUA_TNONE`)
  from an explicit Lua `nil`, and lets a result read the factual count Lua returned instead of assuming the declared
  arity; the Engine API grammar gains matching `opt:`, `opt-result:` and `rest:` declarations, and every curated spec
  must now declare the `contract: ce77` header.
- `AobScanner.TryScanWithinBounds` runs an exhaustive or a deadline-bounded, cooperatively terminable AOB scan over an
  explicit target range, and `TryFindFirstFoundWithinBounds` stops at the first match; both accept byte-array
  patterns and explicit range bounds. The deadline/termination overloads and the first-found scan are marked
  `[Experimental]` (`CESDK5010`, `CESDK5011`, build errors unless acknowledged) until their exact-host evidence lands.
- `TargetReleaseStatus.RefusedRuntimeChanged` reports that a target-bound owner was consumed without any Cheat Engine
  call because the Lua runtime identity that created it (attach epoch or state generation) is no longer current.
- `RuntimeInfo.TryDeriveTargetArchitecture` derives the target CPU architecture from Cheat Engine's own instruction-
  family and bitness facts.
- Diagnostics `CESDK9102` (a direct plugin-library consumer sets `PublishAot=true`) and `CESDK0006` (a method exports
  a classic `CEPlugin_*` native entry point) flag the two plugin shapes CheatEngine.SDK does not support; `CESDK1020`
  flags a `PointerSize` built from the plugin process width instead of a Cheat Engine observation.
- `LuaRuntime.AdmitWorkerThreads()` (`[Experimental("CESDK5001")]`) and `AdmitMainThreadOnly()` switch the Lua thread
  admission policy read by the new `LuaRuntime.ThreadAdmission` property; `TryAcquireOperationWithOutcome` reports the
  factual `LuaAdmissionStatus` (`Admitted`, `Detached`, `ThreadNotAdmitted`, `ExternalStateReset`, …) of an admission
  attempt instead of only a boolean or an exception.
- `LuaRuntime.ExternalStateResetDetected` reports that Lua was reset outside the SDK's own `resetLuaState` path.
- `HostLog.IdentifyOnEnable` and the `CHEATENGINE_SDK_IDENTIFY_ON_ENABLE` environment variable opt into one bounded,
  path-free `CheatEngineSdkIdentification: …` log entry per enable attempt (SDK version and commit, bridge and Lua
  module fingerprints, host and runtime facts).
- A C2 native hostfxr host emulator (`tests/native-host-emulator`) measures plugin coexistence (separate and shared
  loader folders, the default and component ALC routes) in CI without contacting a live Cheat Engine host.

### Changed

- Untagged builds are versioned `2.0.0-alpha.0.N` with `AssemblyVersion` 2.0.0.0, so the `[GeneratedCode]` attribute
  that the generators emit carries 2.0.0.0.
- Building this repository requires .NET SDK 10.0.401 exactly (`global.json` `rollForward: disable`), and every
  project restores against a committed NuGet lock file. Plugin projects that consume the package are not affected.
- The packaged native Lua protection bridge is built by CI with a pinned MSVC toolset (14.44) and Windows SDK
  (10.0.26100.0), and a second build and a build from a copy in another directory must produce the same bytes; the
  toolchain facts are published with every CI run.
- `native/cheatengine-sdk-lua-bridge/bridge-audit-manifest.json` now describes the committed bridge DLL and its sources,
  and a test checks it against the committed file.
- Releases are created as drafts with the SPDX 2.2 SBOM, provenance and SBOM attestations, `SHA256SUMS`, sigstore
  bundles and a release tuple, and are verified on nuget.org before they are published; the packaging tests run
  against the exact package that is published.
- Documentation no longer links to the retired `documentations/` tree, and no narrative documentation is recreated
  under a repository `docs/` folder; a repository test rejects dead links, local paths and relative links in the
  packed README.
- The CE 7.7 live probe is now compiled with the solution.
- A target that reports the x86 instruction family together with the 64-bit flag — how Cheat Engine reports every x64
  target — now resolves to the `X64` architecture instead of being refused as a contradictory profile.
- Integer, address and pointer marshallers refuse a Lua float at or above 2^53 instead of narrowing it silently.
- A zero-match `AOBScan` is modeled as the factual `AobScanStatus.NoResult`, matching how Cheat Engine 7.7 reports it
  (no value, read as `nil`); it is never presented as a "no matches" classification.
- `PointerSize.FromArchitecture` is obsolete (`CESDK7001`); read the target bitness or configured pointer size from
  Cheat Engine instead.
- **Breaking, not reported by ApiCompat:** every SDK-owned outcome enum added since 1.0.0 now starts at `Unknown = 0`
  instead of reading a default value as success: `LuaOperationStatusKind`, `LuaGlobalPushStatus`,
  `InstructionOperationStatus`, `ProcessOperationStatusKind` and `AobScanStatus`. None of these enums existed in the
  published 1.0.0 package, so ApiCompat does not see the renumbering.
- **Breaking:** the `Callback` fields of `AddressListPluginInit` and `DisassemblerContextPluginInit` changed from a
  typed function pointer to `void*`.
- **Breaking:** `MemoryAccessFailure.DestinationTooSmall`, `WriteFailed` and `InvalidResult` were renumbered from 4, 5
  and 6 to 5, 8 and 9.
- **Breaking, not reported by ApiCompat:** `LuaClassAttribute` and `LuaPropertyAttribute` no longer set
  `Inherited = false`, and `MemoryScanSession.Scanner` and `MemoryScanSession.Results` are now marked
  `[RequiresPluginEnabled]`, so calling them from plugin startup code reports `CESDK1001`.
- **Breaking, behavioral, not reported by ApiCompat (ADR-07, F04):** Lua operations are admitted only on the
  plugin's captured main thread, or inside a callback the host itself invoked, by default; a worker thread that was
  previously admitted is now refused before Cheat Engine's Lua state provider is ever called. `MainThread.Invoke`'s
  worker-side `synchronize` hand-off is unaffected: it is the one documented default exception. Admitting arbitrary
  worker threads is the new `[Experimental("CESDK5001")]` opt-in above, held unqualified until Q19 passes at both a
  local and a two-copy qualification run.
- Every remaining unqualified "one Lua binding per plugin" or "one load context hosts one plugin" claim in source and
  README text was reworded to what the SDK can actually observe: one binding per loaded `CheatEngine.SDK.Lua`
  assembly instance.
- The generated plugin name is still copied through the process ANSI code page; a non-ASCII name's exact behavior is
  documented as unqualified pending a future host-based validation run (no local Cheat Engine qualification is
  available for this release).

### Removed

- **Breaking:** removed the obsolete host-symbol compatibility flag `UseHostSymbolTable` from `AddressResolutionOptions`
  (its constructor, property accessors and `Deconstruct` change); use `EngineInspection.ResolveHostAddress` for
  host-symbol resolution.

### Fixed

- A symbol registration whose release never reached Cheat Engine is no longer read as a successful release.
- An AOB result list is destroyed once, even when the call that would hand it to its caller cannot proceed.
- A scan is stopped before its session is released, a disposed session refuses further scan members, and a release
  requested from inside the session's own Cheat Engine wait is deferred instead of re-entering it; a bounded scan's
  session is released if staging its allocation fails.
- A log sink that writes back into `HostLog` from its own callback, or that re-enters a plugin lifecycle transition,
  is contained instead of recursing or deadlocking; a registration-rejection log no longer runs while the
  registration lock is held.
- An `resetLuaState()` call the SDK was not told about is now detected on the next admitted Lua operation: old
  callback and subscription owners are refused deterministically, and nothing is released into the replacement Lua
  registry by number. There is still no public SDK reset API.

## [1.0.0] - 2026-09-20

> [!WARNING]
> **Major breaking change: 1.0.0 is a new SDK, not an update of `CESDK` 0.2.1.** The new architecture replaces the
> target framework, the plugin model and the whole public API, so nothing written against 0.1.0 to 0.2.1 works the
> same way. There is no compatibility layer and no deprecation period. A plugin has to be rewritten against the new
> API, starting from the [quick start](README.md#quick-start). A plugin that stays on `CESDK` 0.2.1 keeps building as
> before.

### Added

- One `CheatEngine.SDK` NuGet package that embeds the SDK libraries, the entry point and Lua binding generators, and
  the analyzers.
- A generated `CESDK.CESDK.CEPluginInitialize` entry point for the class marked `[CheatEnginePlugin]`, and the plugin
  lifecycle behind it: `CheatEnginePlugin`, `PluginContext`, main thread access, and logging.
- `[LuaFunction]` and `[LuaGlobal]` bindings on top of a managed Lua 5.3 layer that binds to the Lua library Cheat
  Engine already loaded.
- Eight analyzer rules from `CESDK0001` to `CESDK2004`, with code fixes for `CESDK0001` and `CESDK1004`.
- The Cheat Engine object model in `CheatEngine.SDK.Engine`: borrowed and owned handles, `Address`, enums, and
  generated memory read and write wrappers.

### Changed

- The SDK targets .NET 10 and C# 14 on Windows x64, replacing the `netstandard2.0` wrapper published as 0.1.0 to 0.2.1.
- Consumers need .NET SDK 10.0.401 or later. The analyzers and generators are built against Roslyn 5.9, and older
  compilers report `CS9057` and skip them.
- The plugin base class moved to `CheatEngine.SDK.Hosting.Plugin`. The plugin name comes from
  `[CheatEnginePlugin("Name")]`
  instead of an overridden `Name` property, and `OnEnable` and `OnDisable` are abstract and run on the main thread.
- The SDK is consumed as the `CheatEngine.SDK` package only. Compiling SDK sources into the plugin project no longer
  applies, and the entry point is generated into the plugin assembly.
- Cheat Engine is no longer reached through one facade per feature. A plugin declares the Cheat Engine Lua functions
  it needs with `[LuaGlobal]` and exposes its own with `[LuaFunction]`, or works with the `CheatEngine.SDK.Engine`
  types. The generated memory wrappers cover `readInteger`, `writeInteger`, `readQword` and `writeQword`.
- Failures are no longer wrapped in the project-specific exception hierarchy from earlier releases. Try members
  return `bool` or `LuaStatus`, and `LuaException` reports a failed Lua call.
- Work that must run on the main thread goes through `MainThread` in `CheatEngine.SDK.Hosting.Threading`, and logging
  goes through the host.

### Removed

- The earlier static facades, among them `Process`, `MemoryAccess`, `AobScanner`, `MemScan`, `Debugger`, `Dbvm`,
  `AddressList`, `StructureManager` and `Injection`.
- The earlier `Synchronize`, `LuaExecutor`, `LuaLogger`, `LuaNative`, `LuaUtils` and `PluginLogger` helpers.
- The earlier project-specific exception hierarchy.
- The NLog dependency.

[3.1.0]: https://github.com/CheatEngineNet/CheatEngine.SDK/releases/tag/v3.1.0
[3.0.0]: https://github.com/CheatEngineNet/CheatEngine.SDK/releases/tag/v3.0.0
[2.0.2]: https://github.com/CheatEngineNet/CheatEngine.SDK/releases/tag/v2.0.2
[2.0.1]: https://github.com/CheatEngineNet/CheatEngine.SDK/releases/tag/v2.0.1
[2.0.0]: https://github.com/CheatEngineNet/CheatEngine.SDK/releases/tag/v2.0.0
[1.0.0]: https://github.com/CheatEngineNet/CheatEngine.SDK/releases/tag/v1.0.0
