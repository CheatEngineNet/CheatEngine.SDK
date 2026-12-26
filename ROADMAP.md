# SDK development and verification

Updated December 26, 2026. SDK owns the host ABI, managed plugin lifecycle, Lua stack and typed CE primitives.
[Client](https://github.com/CheatEngineNet/CheatEngine.Client) owns activation-scoped workflows and dependency
injection. MCP consumes a reviewed pair of source commits. Keep CE bindings here so each consumer does not
have to implement its own version, stack and ownership checks.

## Implemented in source

| Area | Evidence and maintenance |
| --- | --- |
| Host version diagnostics | [#131](https://github.com/CheatEngineNet/CheatEngine.SDK/pull/131) classifies a complete file version. Keep unknown builds unverified. Host version, binary identity and feature qualification are separate checks. |
| Structure definitions | [#133](https://github.com/CheatEngineNet/CheatEngine.SDK/pull/133) adds [bounded header and field reads](src/CheatEngine.SDK.Engine/README.md#inspect-a-structure). [Native Lua tests](tests/CheatEngine.SDK.Engine.Tests/Inspection/StructureCatalogTests.cs) cover stack restoration, activation changes, threading, bad host data, capacity and text limits. |
| Protected Lua calls | [`LuaRuntimeOperation.TryExecuteChunk`](src/CheatEngine.SDK.Lua/README.md#protected-text-chunks) keeps stack frames and error extraction in the SDK. Client retains the explicit opt-in and its main-thread dispatcher. |
| Package consumers | The [build and test gates](CONTRIBUTING.md) cover API baselines, generators, analyzers, templates, package consumers and Native AOT. Maintain XML comments and `PublicAPI.Unshipped.txt` with every public change. |
| Cross-runtime smoke test | The [two-field fixture and input hashes](tests/CheatEngine.SDK.LivePlugin/README.md#verify-structure-inspection) record a private SDK package on CE x64 7.7.3.10978 with .NET 11.0.1 and 10.0.15. Client checks the same layout through Q57. |

## Release gates still open

- SDK 3.0.0 is the [published baseline](CHANGELOG.md#300---2026-12-13). It predates the new structure
  and protected chunk APIs. Publish and verify a containing SDK before updating Client's production NuGet floor. Use .NET 11
  by default and keep the .NET 10 consumer gate.
- CE 7.7.0.10621 remains **unverified for these changes**. The [live probe](tests/CheatEngine.SDK.LiveProbe/README.md#safety-boundary)
  identifies the reviewed binaries. Check any other build independently. A passing fixture on one build
  does not establish support across a version range.
- For a release, run the [qualification procedure](RELEASING.md) against the actual candidate, including
  lifecycle, rollback and coexistence checks. Record package, executable and script hashes, architecture,
  runtime, scenario and outcome. Use a disposable offline Windows Sandbox or VM and a disposable target.
  Keep restricted CE files out of the repository.

## History

The [September plan and retired SDK-0xx identifiers](https://github.com/CheatEngineNet/CheatEngine.SDK/blob/809240a6598181b2944f1bade42032ea38f5519c/ROADMAP.md#historical-plan-september-2026)
are retained for older issue links. Use the current [changelog](CHANGELOG.md), tests and release evidence
when deciding what consumers can use.
