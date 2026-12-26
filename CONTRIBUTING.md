# Contributing to CheatEngine.SDK

Thanks for contributing. CheatEngine.SDK is a Windows x64 SDK for .NET 11 and .NET 10 Cheat Engine 7.7 plugins. Keep changes
focused, preserve existing patterns, and update documentation when behavior or public APIs change.

## Prerequisites

- Windows x64
- .NET SDK 11.0.101 exactly, plus SDK 10.0.405 for the compatibility lane and .NET 10 runtime. [`global.json`](global.json) sets `rollForward: disable`, because the NuGet lock files
  record the packages that the SDK adds implicitly. Install it with
  `winget install Microsoft.DotNet.SDK.11 --version 11.0.101`.
- PowerShell 7 (`pwsh`): every workflow step runs in it (`defaults.run.shell: pwsh`); useful for rehearsing a CI step
  locally.
- Git

Ordinary managed work uses the checked-in Lua bridge and does not need a C toolchain. If you change [
`native/cheatengine-sdk-lua-bridge`](native/cheatengine-sdk-lua-bridge/README.md), also install xmake and a Windows x64
C toolchain.

## Build and test

Run these commands from the repository root:

```powershell
dotnet restore CheatEngine.SDK.slnx --locked-mode
dotnet build CheatEngine.SDK.slnx -c Debug --no-restore
dotnet test --solution CheatEngine.SDK.slnx -c Debug --fail-skips on
dotnet test --solution CheatEngine.SDK.slnx -c Release --fail-skips on
```

A locked restore fails when a lock file no longer matches the projects; see
[Lock files and Dependabot](#lock-files-and-dependabot). Locally, the packaging tests pack the SDK themselves; in CI
they consume the exact package of the run.

To create the package locally:

```powershell
dotnet pack src/CheatEngine.SDK -c Release -o artifacts/nuget
```

The pack validates the API against the published CheatEngine.SDK 3.0.0 package, so it needs nuget.org once, and it
embeds the SPDX SBOM.

For manual host validation, use the [live-plugin guide](tests/CheatEngine.SDK.LivePlugin/README.md).

## Continuous integration

Pull requests run `Pull request CI`, pushes to `main` run `Main CI`, and version tags run `Release`. All three call the
reusable [`ci.yml`](.github/workflows/ci.yml), which builds each thing once and passes it on as an artifact. Every job
runs on a pinned runner label (`windows-2025` or `ubuntu-24.04`), every restore is locked against the committed lock
files, and no job uses a NuGet cache. Every step is a direct `dotnet`/`xmake`/`gh` CLI call or a standard action, never
a bespoke script: run the commands in a job's steps locally to rehearse it.

| Job                           | What it checks                                                                                                                                                                                                                                                                                                                                                                                                        |
|-------------------------------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `native`                      | Builds the Lua protection bridge with the pinned xmake, MSVC toolset and Windows SDK; checks that the checked-in DLL was built from the checked-in sources; builds the classic ABI fixture facts. A CI-built DLL that differs from the checked-in one is a notice, not a failure.                                                                                                                                    |
| `build-test` (Debug, Release) | Builds the solution once per configuration. Release packs first and checks the single nupkg, its nuspec identity, its SBOM and its bridge; the packaging tests then consume that exact file through `CESDK_PACKAGED_UMBRELLA_NUPKG`, and the same file is uploaded as `nuget-package`. Debug excludes the packaging tests by trait (`--filter-not-trait "Category=Packaging"`), compares the ABI fixture facts and collects coverage. |
| `aot`                         | Publishes and runs the Native AOT probes.                                                                                                                                                                                                                                                                                                                                                                             |
| `native-host-emulator`        | Builds the C2 hostfxr host emulator (`tests/native-host-emulator`) under the pinned MSVC toolset; the Debug `build-test` leg downloads it and runs `NativeHostEmulatorTests` against it. It never contacts or qualifies a live Cheat Engine host.                                                                                                                                                                   |
| `sonda` | Runs the Sonda quality gate with coverage from the Debug tests. |
| `lint`                        | Runs actionlint and zizmor with offline audits, each pinned by version (and, for actionlint, checksum).                                                                                                                                                                                                                                                                                                               |
| `format`                      | Verifies the whitespace formatting of every C# file, including projects outside the solution.                                                                                                                                                                                                                                                                                                                        |
| `dependency-review`           | Reviews dependency changes of pull requests against `.github/dependency-review-config.yml`; other events record a notice.                                                                                                                                                                                                                                                                                            |
| `lock-files`                  | Restores the solution and every out-of-solution project with `--locked-mode`: the committed lock files must equal a fresh restore.                                                                                                                                                                                                                                                                                    |
| `sdk10`                       | Restores, builds and runs portable tests with an isolated SDK 10.0.405, then tests the SDK 11-built package with that SDK. The package runtime consumer executes generated Lua bindings. |
| `gate`                        | Produces `CI / Gate` from the results of every job above.                                                                                                                                                                                                                                                                                                                                                             |

Both `build-test` legs run every `tests/**/*.Tests` module in a single `dotnet test --solution` call with
`--fail-skips on`, and hang and crash dumps. A skipped test fails the run, and the packaging tests are excluded from
Debug by trait, never skipped.

### Required checks

`CI / Gate` is the only required check. There is no merge queue.

The `CI / Gate` check requires Sonda to pass on pull requests, pushes to `main`, and manual CI runs.
The release workflow omits Sonda and compiles and tests the tagged package. Drafts run CI when marked ready for review.

Give the pull request an imperative title of at most 72 characters (no trailing period, no Conventional Commit or area
prefix): pull requests are squash-merged, and the title becomes the commit subject on `main`. Record consumer-visible
changes under `[Unreleased]` in [`CHANGELOG.md`](CHANGELOG.md) in the same pull request.

Advisory workflows run outside the gate: CodeQL (C#, C/C++ and the workflows), OpenSSF Scorecard, the online zizmor
audits, and the NuGet dependency graph submission. CodeRabbit reviews every pull request, but its findings and
pre-merge checks are advisory.

### Static analysis with Sonda

[Sonda](https://github.com/lvaoliveira/sonda) scans the repository on a Linux runner and imports Cobertura coverage
from the Debug test run. The job summary shows the new-code gate, and the `sonda-report` artifact contains the full
JSON report, including analyzer warnings. `sonda.toml` defines the scan scope and thresholds. Pull requests use the
base commit's policy once it contains the configuration. Tests stay in the scan, while coverage measures product
source and generators.

Sonda 0.4.1 matches files by path. CI follows C# renames detected by Git at 90% similarity or above within
one directory or from `libs/`, `analyzers/` or `source-generators/` to `src/` with the rest of the path unchanged.
In the runner's temporary comparison,
the original base content appears under the new path. Git checks that the base differs only by exact renames
and that the scanned tree is identical to the checkout. All edits, new files, coverage rules and thresholds
still apply. Neither temporary commit is pushed.

For a local survey, install the version pinned in `.github/workflows/sonda.yml` using the
[Sonda release instructions](https://github.com/lvaoliveira/sonda/blob/v0.4.1/docs/install.md) and run
`sonda scan . --new-code none --no-gate`. For upgrades, update the version and Linux asset SHA-256 together and
verify the upstream GitHub build attestation.

### Workflow changes

- `WorkflowContractTests` in the
  [`tests/CheatEngine.SDK.Repository.Tests`](tests/CheatEngine.SDK.Repository.Tests/README.md) project freeze the
  pipeline: job ids and names, `gate.needs` (a job missing from it fails), SHA-pinned actions, pinned
  runners, timeouts, locked restores and the reserved artifact names. Change a workflow and its tests in the same pull
  request.
- Dependabot does not update `runs-on`. Move to a new runner image in one pull request that changes every workflow
  together with the label lists of the Repository tests.

### Flaky tests

Required runs never retry a test. With `--fail-skips on` a skipped test fails the run, so a flaky test cannot be hidden
with `Skip`: fix it or delete it in the pull request that finds it.

### Run the checks locally

```powershell
dotnet format whitespace . --folder --verify-no-changes --exclude artifacts   # the format job
actionlint                                                                     # 1.7.12, from the repository root
zizmor --offline .github                                                       # 1.33.1, reads .github/zizmor.yml
dotnet restore CheatEngine.SDK.slnx --locked-mode                             # the lock-files job
```

### Running the native host emulator locally

```powershell
./tests/native-host-emulator/build.ps1 -OutputDirectory artifacts/native-host-emulator
$env:CESDK_NATIVE_HOST_EMULATOR_DIR = (Resolve-Path artifacts/native-host-emulator).Path
$env:CESDK_NATIVE_HOST_EMULATOR_REQUIRED = 'true'
dotnet test tests/CheatEngine.SDK.Hosting.Tests/CheatEngine.SDK.Hosting.Tests.csproj -c Debug --filter-class "*NativeHostEmulatorTests"
```

Without the environment variables, the module is green through the same required-mode opt-out pattern as the classic
ABI fixture; with `CESDK_NATIVE_HOST_EMULATOR_REQUIRED` unset or `false`, an absent emulator directory is skipped, not
required.

## Lua concurrency contract

`LuaRuntime` admits Lua work only on the plugin's captured main thread by default (ADR-07), with one documented
exception: the worker-side half of `MainThread.Invoke`'s `synchronize` hand-off. Admitting arbitrary worker threads is
an explicit, `[Experimental("CESDK5001")]` opt-in (`LuaRuntime.AdmitWorkerThreads()`), held unqualified until Q19
passes at both C3 (local qualification) and C4 (two-copy qualification) — see
[`src/CheatEngine.SDK.Hosting/README.md`](src/CheatEngine.SDK.Hosting/README.md) for the full contract text and
[`analyzers/docs/CESDK5001.md`](analyzers/docs/CESDK5001.md) for the diagnostic. An external `resetLuaState()` call the
SDK was not told about is detected deterministically and refuses old owners; there is no public SDK reset API.

## Style and analyzers

- Follow [`.editorconfig`](.editorconfig): UTF-8, tab-based C# indentation (spaces only for continuation alignment), and
  two-space configuration/project-file indentation. [`.gitattributes`](.gitattributes) owns working-tree line-ending
  normalization: CRLF, except the LF-pinned bridge inputs `cheatengine_sdk_lua_bridge.c` and `xmake.lua`, whose hashes
  are embedded in the bridge DLL.
- Formatting is part of the build: `EnforceCodeStyleInBuild` turns the style rules, including IDE0055 formatting, into
  errors. Run `dotnet format CheatEngine.SDK.slnx --no-restore` before committing; the `format` job also checks the
  projects outside the solution.
- Use file-scoped namespaces, explicit accessibility, PascalCase public members, and the local naming patterns already
  present.
- Public APIs require XML documentation. Builds treat compiler and analyzer diagnostics as errors, except for configured
  exceptions. The analysis level stays pinned to `10.0-recommended` across both SDK lanes.
- Do not use LINQ, including query expressions or `System.Linq` operators. Prefer explicit loops and collection APIs.
- Preserve native Lua identifiers and ABI layouts. Avoid unrelated refactors.

The package includes analyzers and code fixes. Keep their projects in `src/` and the help pages in
`analyzers/docs/` so links from installed packages keep working. See the [diagnostic reference](analyzers/docs/README.md) for the `CESDK`
rules and their fixes.

## Public API and compatibility

- The six shipping libraries under `src/` track their public API in `PublicAPI.Shipped.txt`, the surface of the
  published 3.0.0 package, and `PublicAPI.Unshipped.txt`, the changes since 3.0.0. A public API change updates
  `PublicAPI.Unshipped.txt` in the same commit (RS0016 and RS0017 fail the build otherwise). `PublicAPI.Shipped.txt`
  changes only at a release.
- Preserve shipped signatures and behavior when adding a replacement. Document parameters, results, errors and
  ownership in XML. For a planned deprecation, name the replacement in the XML summary and changelog, provide a
  migration example, and check existing consumers with warnings as errors before introducing a warning-only
  `[Obsolete]` diagnostic with a stable ID and help link. Keep the old implementation callable until a major release.
- Every pack is validated against CheatEngine.SDK 3.0.0. An intentional break is declared in
  `src/CheatEngine.SDK/CompatibilitySuppressions.xml`, with its `*REMOVED*` line and a CHANGELOG entry. The file is
  regenerated locally by the maintainer who integrates the change, never by CI.
- An enum added since 1.0.0 that reports a status or an outcome starts with a neutral zero member (`Unknown`); enums
  that mirror Cheat Engine constants keep their 1.0.0 members.

`CompatibilitySuppressions.xml` is regenerated only by the integrator, locally, with
`dotnet pack src/CheatEngine.SDK -c Release -p:ApiCompatGenerateSuppressionFile=true`; CI never passes that property.

## Lock files and Dependabot

- Every project restores against a committed `packages.lock.json`; projects with SDK-specific implicit ILLink or ILCompiler dependencies also use `packages.sdk11.lock.json` under SDK 11. Regenerate one with
  `dotnet restore <project> --force-evaluate` (never combined with `--locked-mode`, NU1005), on Windows with the pinned
  SDK, after any change to `Directory.Packages.props`, a package reference, a project file or `global.json`, and commit
  the result on its own (`Regenerate lock files after <reason>`). Never edit a lock file by hand; on a merge conflict,
  take either side and restore again.
- Dependabot NuGet pull requests do not regenerate the SDK-implicit entries: check out the branch
  (`gh pr checkout <number>`), restore each changed project with `--force-evaluate`, commit and push.
- For a Dependabot `dotnet-sdk` pull request, install the new SDK, restore every project with `--force-evaluate`,
  make the `global.json` `errorMessage` name the new version, and update the documentation that names the SDK.

For SDK or package updates, run `pwsh -File eng/Update-NuGetLocks.ps1` from the repository root on Windows under both SDKs: first with the committed SDK 11 pin, then temporarily select SDK 10.0.405 in `global.json` and run it again. Restore the committed SDK 11 pin afterward. Each run regenerates and checks the lock files selected for that SDK.
The **Generate NuGet lockfile patch** workflow also runs when a PR changes the SDK or central
package pins and can be dispatched on a branch for other dependency updates. If it produces a `nuget-lockfiles` artifact, download it, review
the diff, apply `nuget-lockfiles.patch` to the same checkout with `git apply`, and commit the regenerated locks.
The workflow only prepares an artifact; it has no repository write access and does not replace required checks.

## NuGet audit

Restore audits every direct and transitive package. High and critical advisories (NU1903, NU1904) fail every build;
lower severities are warnings. An advisory suppression is a last resort: only in `Directory.Build.props`, with a
justification and an expiry date, and never in a stable release.

## Repository guards

The MSBuild guards `CESDK9003` to `CESDK9009` fail the build when the supply-chain policy is weakened: the PublicAPI
files, the analysis-level pin, lock files and Central Package Management, package validation, the major version that
declared breaks require, the SBOM, and the NuGet audit. `Directory.Build.targets` and `Directory.Build.props` give the
condition and the fix of each one, next to the guard itself.

## Qualification evidence

Evidence has five levels: C0 static contract, C1 managed tests, C2 native fixture, C3 the exact Cheat Engine host with
the plugin loaded, and C4 several components. A C1 or C2 result is never presented as host-qualified, and no document
states a global percentage. A test that evidences a scenario carries `[Trait("Qualification", "Qxx")]` naming the Qxx
scenario of the audit's register (Q01-Q48) and the level it reaches. There is no local exact-host qualification
runner or committed evidence tree in this repository; C3/C4 evidence, when gathered, is described in the pull request
and release notes.

## Documentation

Keep relative Markdown links exact-case and resolvable, and never restore or link the retired `documentations/` tree.
Narrative documentation (qualification protocol, catalogues, migration guides) is not recreated under a repository
`docs/` folder; it lives outside both repositories, under the maintainer's own notes. A README packed into the NuGet
package uses absolute `https://` links only.

## Branches and pull requests

1. Update your local `main`, then create a focused branch from it.
2. Make the smallest change that solves the problem.
3. Run the relevant build, test, and package commands.
4. Open a pull request against `main`; do not push directly to the protected branch.
5. Record consumer-visible changes under `[Unreleased]` in [`CHANGELOG.md`](CHANGELOG.md).

Fill in the pull request template: state the problem, resulting behavior, validation commands and results, the
qualification level of the evidence, public API and release impact, and any remaining live-host limitations. Include
documentation changes that the work requires. Pull requests are squash-merged once `CI / Gate` passes, so the pull
request title becomes the commit subject on `main`.

## Commits

Use focused commits with an imperative subject of at most 72 characters, without a Conventional Commit prefix or a
trailing period, such as `Fix CI validation findings`. The body explains why. Regenerated lock files go in their own
commit. Do not add `Co-authored-by` trailers.

## Security

Report vulnerabilities privately, as [`SECURITY.md`](SECURITY.md) describes, never in a public issue, discussion or pull
request.

## Releases

Versions are derived by MinVer from the nearest `v*` tag; the current minimum major/minor line is `3.1`, as configured
in [`Directory.Build.props`](Directory.Build.props). Pushing a valid `v<major>.<minor>.<patch>` tag (an optional SemVer
prerelease is allowed) starts the draft-first release workflow. It builds and tests the tag, attests the package
(provenance and SPDX 2.2 SBOM), and creates a draft release with the package, the SBOM, `SHA256SUMS` and the sigstore
bundles. After manual approval on the `nuget` environment it publishes that exact package, verifies it on nuget.org,
and only then publishes the release, whose notes are the `CHANGELOG.md` section of that version. See
[`RELEASING.md`](RELEASING.md), including its [qualification](RELEASING.md#qualification) expectations for a stable
release.
