# CheatEngine.SDK.SourceGenerators.EngineApi.Tests

**[Current SDK documentation](https://cheatenginenet.github.io/docs/sdk/)**

Tests for `EngineApiGenerator`, the repository-internal generator that turns a spec file into typed wrappers for
`CheatEngine.SDK.Engine`.

## Objective

Prove that a `*.cheatengine-sdk-api.txt` spec file becomes exactly the wrapper code `CheatEngine.SDK.Engine` needs.
Invalid input reports
a localized diagnostic instead of silently removing API, and the wrappers work against a real Lua 5.3 library.

## Why it exists

`CheatEngine.SDK.Engine.Generated.MemoryScalars` is generated from
`source-generators/CheatEngine.SDK.SourceGenerators.EngineApi/Specs/memory-scalars.cheatengine-sdk-api.txt`. A wrong
emitter would ship
wrong wrappers without a compile error. The generator never ships in the package, and this project guards its emitter
directly. See the [generator README](../../source-generators/CheatEngine.SDK.SourceGenerators.EngineApi/README.md).

## How it works

| Suite          | What it proves                                                                                                                                                                                                |
|----------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Parsing        | `SpecFileParser.Parse` and `IsSpecFile` handle the grammar (`contract: ce77`, `opt`, `opt-result`, `rest`, `form: outcome`) and report issues; every production spec parses clean (`ProductionSpecsTests`)    |
| Fuzzing        | FsCheck generates 1,000 cases per property for arbitrary UTF-16 input, duplicate rejection and ordering, and complete-model equivalence across LF/CRLF/CR (`SpecFileParserFuzzTests`)                       |
| Emission       | Exact text of a wrapper body, one cache field per global, the global namespace, a clean compilation                                                                                                           |
| Diagnostics    | A malformed entry is `CESDK3001`, a conflicting identity `CESDK3002`, a missing ce77 contract `CESDK3003`, an invalid optional argument or result `CESDK3004`/`CESDK3005` (`EngineApiDiagnosticCatalogTests`) |
| Silence        | A foreign file name, a header-only file, or no spec at all emits nothing and reports no diagnostic                                                                                                            |
| Incrementality | An unrelated edit recomputes nothing, and one spec change reruns only that file's output                                                                                                                      |
| End to end     | Emitted wrappers are compiled, loaded and called against Lua stand-ins, including the optional grammar (`EngineApiOptionalEndToEndTests`)                                                                     |

The generator reads only `AdditionalTextsProvider`. So the harness compiles an almost empty compilation and passes spec
text through `InMemoryAdditionalText`. The compilation references the real `CheatEngine.SDK.Annotations`,
`CheatEngine.SDK.Lua.Interop` and
`CheatEngine.SDK.Lua`, but not `CheatEngine.SDK.Engine`, because the generated file becomes part of that assembly.
`Infrastructure/Address.cs` declares a stand-in `CheatEngine.SDK.Engine.Values.Address` with the members the wrappers
call.
Generated code loads into its own load context that falls back to the test process, so it reaches the same `LuaRuntime`
the test attaches.

End-to-end tests carry `Category=NativeLua` and join the serial `LuaRuntimeSuite` collection. The library lookup and the
skip reason are described in [
`tests/CheatEngine.SDK.Tests.Shared/README.md`](../CheatEngine.SDK.Tests.Shared/README.md). The other suites
need no Lua DLL, so a
default run never ends with zero executed tests.

## Run the tests

```powershell
dotnet test --project tests/CheatEngine.SDK.SourceGenerators.EngineApi.Tests
dotnet test --project tests/CheatEngine.SDK.SourceGenerators.EngineApi.Tests --filter-trait "Category=NativeLua"
```

## Promise

The FsCheck properties run in every normal Debug and Release suite through the existing xUnit/MTP runner. A failing
property fails CI and reports a replay seed and counterexample. The generated-input checks are bounded by an end size
of 128 and require no native library. They supplement the curated parser and generated-code regression tests.

- Generated code compiles with no warning and no generator diagnostic, and its text is pinned (`EmissionTests`).
- An invalid spec or CE 7.7 contract emits no file and reports a location-rich diagnostic; ignored and header-only specs
  are silent (`NoOutputTests`, `DiagnosticsTests`).
- A public `Address` is preserved for arguments, `out` results and returns; duplicate generated identities never reach
  C# compilation (`EmissionTests`, `DiagnosticsTests`).
- Unchanged input recomputes nothing, and step values hold no Roslyn objects (`IncrementalityTests`).
- The 32-bit and 64-bit wrappers use independent storage, a detached runtime throws, and the warm success path allocates
  nothing (`MemoryScalarsEndToEndTests`).
- Every production spec declares `contract: ce77` and parses without an issue, and the committed memory-scalars output
  is byte-for-byte unchanged by the new grammar (`ProductionSpecsTests`, `EmissionTests`).
- `opt` arguments, `opt-result` and `rest` results behave as declared on a real Lua state
  (`EngineApiOptionalEndToEndTests`), and the `Address` facade converts through `ulong`, never through a floating-point
  step (`EmissionTests`, traited `Qualification=Q21`).
