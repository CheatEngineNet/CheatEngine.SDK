# CheatEngine.SDK Roadmap

**Updated December 22, 2026.** Outcome-based plan, not a delivery-date commitment. Current published baseline: SDK 3.0.0, used by Client 2.0.0 and MCP 2.1.0; see [changelog](CHANGELOG.md#300---2026-12-13) and [host profiles](tests/CheatEngine.SDK.LiveProbe/README.md#safety-boundary). Historical September work-item IDs and dependencies are preserved below.

## Current development priorities

Package semantic versions are independent of CE host file versions. SDK owns host-version references and native capability observations; Client consumes the released containing SDK artifact, and MCP consumes the exact reviewed SDK/Client pair. Do not copy separate version tables into runtime layers. Distinguish the declared minimum (7.7.0.10621 x64), latest recorded host reference (7.7.3.10978 x64), and the upstream release (the [official Patreon posted 7.7.3 on November 23](https://www.patreon.com/cheatengine/posts/cheat-engine-7-7-176197582)). A version match alone does not establish an executable hash, native ABI, .NET host runtime or feature qualification. Report unknown/newer builds as unverified. Keep .NET 11 default and the existing .NET 10 compatibility profile unless separately reviewed.

**Release qualification:** maintain evidence of exact host build, executable/script hashes, architecture, .NET runtime, package versions/hashes, test scenario and actual outcome. Verify the declared minimum and newest official builds separately, plus relevant intermediate builds when genuinely available; do not infer every build in the range from endpoint tests. Use fresh disposable Windows Sandbox/VM sessions and disposable development targets, not the owner's installed CE. Do not redistribute restricted CE binaries or automatically trust changed hashes. Driver/hypervisor-specific cases may require a separate suitable environment. Portable CI/fixtures, exact packaged-consumer tests, and live host qualification are separate gates; report skipped and unknown results truthfully.

| Priority | Work | Evidence / exit criteria |
|---|---|---|
| P0 | Current host-version diagnostics and one source of truth | [Draft #131](https://github.com/CheatEngineNet/CheatEngine.SDK/pull/131) introduces reference endpoints and typed relations. Exact-source assertions passed on .NET 10 and 11; full locked restore/package/Windows tests pending. Preserve native exact-host and ABI checks. |
| P0 | Disposable host compatibility matrix | Reuse existing [live probe](tests/CheatEngine.SDK.LiveProbe/README.md), qualification target, Client private-copy runner and MCP smoke runner. Automate safe preparation/evidence collection where practical; review new official builds before widening support. |
| P1 | Native interop and lifecycle reliability | Expand deterministic tests for thread affinity, activation rollback, re-enable, multi-plugin coexistence and stale Lua-state ownership. Publish diagnostics only for proven host rules; retain managed plugin loading rather than assuming Native AOT DLL unload support. |
| P1 | Typed UI/forms and structure foundations | Inventory official CE Lua/host contracts; start with read-only object/form introspection and ownership-aware wrappers. Verify threading, cleanup and native host evidence before expanding typed wrappers; no guessed bindings. |
| P1 | Generator and developer experience | Improve generated API ergonomics, diagnostics, template compatibility, documentation/IntelliSense and packed-consumer tests. Keep native details owned by SDK, not repeated in Client or MCP. |
| P2 | Release compatibility and performance | Automated public API baseline and package-chain verification; measured startup, allocation and host-boundary latency with disposable test targets. Optimize observed bottlenecks. |

## Historical plan (September 2026)

The `SDK-0xx` work-item pages were retired on 2026-09-22 and are not restored; the identifiers below are plain text.

## Operating boundary

SDK owns CE integration; Client owns developer-facing workflows. Independent reliability fixes need not wait for all SDK
research. Source merged, package shipped, fixture passed and host qualified are separate gates.

## Milestones

| Phase  | Outcome                             | Exit evidence                                                                                                |
|--------|-------------------------------------|--------------------------------------------------------------------------------------------------------------|
| SDK-M0 | Evidence and governance baseline    | Archive-continuity gaps recorded; reviewed governance; source/artifact/support claims distinguished.         |
| SDK-M1 | ABI and host safety qualification   | Layout/signature and lifecycle evidence attached; native AOT loading remains a separate decision.            |
| SDK-M2 | Authoritative integration contracts | Factual outcomes, target identity and ownership contracts have deterministic tests and no Client dependency. |
| SDK-M3 | Memory, scan, and minimum artifacts | Per-primitive gates recorded and minimum containing SDK artifact identified for Client consumption.          |
| SDK-M4 | Assembly and debugger contracts     | Instruction, patch and continuation responsibilities qualified or explicitly deferred.                       |
| SDK-M5 | Advanced capability boundaries      | Each optional family has independent prerequisites; no generic enable-all capability.                        |
| SDK-M6 | Release and ecosystem conformance   | Declared release scope has package hashes, tested profiles and reproducible evidence.                        |

## Epics and implementable work

### SDK-E01 — Evidence, governance, and capability provenance

Maintain the source-indexed execution baseline without inventing audit coverage.

| Work item                                                               | Priority | Prerequisites                                      |
|-------------------------------------------------------------------------|----------|----------------------------------------------------|
| SDK-001 — Establish source, artifact, and capability provenance         | P1       | Refinement and evidence; no declared issue blocker |
| SDK-002 — Inventory the public CE extension surface and host profiles   | P1       | SDK-001                                            |
| SDK-003 — Adopt engineering governance and validate the bootstrap graph | P1       | Refinement and evidence; no declared issue blocker |

### SDK-E02 — ABI, hosting, and deployment qualification

Qualify exact host contracts and preserve the supported managed deployment.

| Work item                                                                              | Priority | Prerequisites |
|----------------------------------------------------------------------------------------|----------|---------------|
| SDK-004 — Qualify classic ABI layouts and conflicting signatures                       | P1       | SDK-002       |
| SDK-005 — Qualify activation admission, shutdown, and plugin coexistence               | P1       | SDK-002       |
| SDK-006 — Decide the NativeAOT plugin loader profile without weakening managed support | P2       | SDK-005       |

### SDK-E03 — Authoritative semantic outcomes and Lua registration

Expose reusable CE semantics without depending on Client policy.

| Work item                                                                | Priority | Prerequisites    |
|--------------------------------------------------------------------------|----------|------------------|
| SDK-007 — Preserve structured outcomes across Lua and Engine primitives  | P1       | SDK-001          |
| SDK-008 — Own built-in runtime, process, symbol, and table Lua contracts | P1       | SDK-007, SDK-002 |
| SDK-009 — Return ownership-aware Lua registration leases                 | P1       | SDK-007, SDK-012 |

### SDK-E04 — Runtime identity and resource ownership

Make runtime/target authority and exception-safe cleanup reusable for every SDK consumer.

| Work item                                                                     | Priority | Prerequisites    |
|-------------------------------------------------------------------------------|----------|------------------|
| SDK-010 — Establish authoritative target identity for effectful operations    | P1       | SDK-007, SDK-002 |
| SDK-011 — Make resource ownership handoff and cleanup exception-safe          | P1       | SDK-010, SDK-007 |
| SDK-012 — Qualify shared Lua state, reset, and protected operation boundaries | P1       | SDK-002, SDK-005 |

### SDK-E05 — Memory and scanning primitives

Provide qualified target reads, AOB outcomes, and scan-session ownership.

| Work item                                                                    | Priority | Prerequisites    |
|------------------------------------------------------------------------------|----------|------------------|
| SDK-013 — Qualify target memory, pointer width, and bounded buffer contracts | P1       | SDK-007, SDK-010 |
| SDK-014 — Separate AOB absence, errors, and execution bounds                 | P1       | SDK-007, SDK-013 |
| SDK-015 — Qualify the existing value-scan session factory                    | P2       | SDK-011, SDK-013 |

### SDK-E06 — Instruction, patch, and debugger contracts

Separate instruction processing, target mutation and immediate callback decisions.

| Work item                                                                   | Priority | Prerequisites             |
|-----------------------------------------------------------------------------|----------|---------------------------|
| SDK-016 — Qualify assembly and disassembly contracts by instruction profile | P2       | SDK-004, SDK-013          |
| SDK-017 — Qualify Auto Assembler patch application and disable ownership    | P1       | SDK-011, SDK-012          |
| SDK-018 — Define synchronous debugger callback and continuation ownership   | P2       | SDK-004, SDK-005, SDK-010 |

### SDK-E07 — Record commands and optional capability families

Deliver exact record semantics early and keep unrelated advanced families independently gated.

| Work item                                                                          | Priority | Prerequisites    |
|------------------------------------------------------------------------------------|----------|------------------|
| SDK-019 — Qualify timer and hotkey subscription ownership                          | P2       | SDK-005, SDK-012 |
| SDK-020 — Partition advanced capability research into independently gated families | P3       | SDK-002, SDK-010 |
| SDK-021 — Expose typed record and symbol mutation ownership                        | P1       | SDK-007, SDK-012 |

### SDK-E08 — Generation, artifacts, and ecosystem conformance

Make published artifacts and generated consumers match the qualified source contracts.

| Work item                                                                   | Priority | Prerequisites                                        |
|-----------------------------------------------------------------------------|----------|------------------------------------------------------|
| SDK-022 — Validate generated bindings and marshalling in packed consumers   | P1       | SDK-007, SDK-009                                     |
| SDK-023 — Publish a traceable minimum contract artifact for Client adoption | P1       | SDK-008, SDK-009, SDK-010, SDK-011, SDK-021, SDK-022 |
| SDK-024 — Establish release qualification and performance evidence          | P2       | SDK-023, SDK-005                                     |

## Execution notes

A phase is an outcome grouping, not a global lock. A research task can proceed while an unrelated reliability fix ships.
The graph specifies technical prerequisites; it does not estimate capacity. Before Client adoption, identify a package
containing every required SDK primitive even when a prior SDK minimum-contract release is already complete.

Create a branch only when a leaf is ready. Keep SDK and Client PRs separate; publish the containing SDK artifact before
declaring dependent Client behavior supported. Parent issue closure is never inferred from a single child PR.
