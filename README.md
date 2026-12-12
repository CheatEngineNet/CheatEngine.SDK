<div align="center">

# CheatEngine.SDK

**[Current SDK documentation](https://cheatenginenet.github.io/docs/sdk/)**

**An unofficial .NET SDK for Cheat Engine plugins.**

[![CI](https://img.shields.io/github/actions/workflow/status/CheatEngineNet/CheatEngine.SDK/main-ci.yml?branch=main&style=flat-square&logo=githubactions&logoColor=white&label=CI)](https://github.com/CheatEngineNet/CheatEngine.SDK/actions/workflows/main-ci.yml)
[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/CheatEngineNet/CheatEngine.SDK/badge)](https://scorecard.dev/viewer/?uri=github.com/CheatEngineNet/CheatEngine.SDK)
[![NuGet](https://img.shields.io/nuget/vpre/CheatEngine.SDK?style=flat-square&logo=nuget&logoColor=white&label=NuGet)](https://www.nuget.org/packages/CheatEngine.SDK)
[![.NET 11](https://img.shields.io/badge/.NET-11.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/11.0)
[![Windows x64](https://img.shields.io/badge/platform-Windows%20x64-0078D4?style=flat-square)](#requirements)
[![MIT license](https://img.shields.io/badge/license-MIT-6e7781?style=flat-square)](LICENSE)

[Get started](#quick-start) · [Examples](exemples/README.md) · [API guide](exemples/api/README.md) · [Diagnostics](analyzers/docs/README.md) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

</div>

CheatEngine.SDK lets you write Cheat Engine 7.7 plugins in C#. It packages the plugin-facing libraries, source
generators, and analyzers needed to generate the entry point Cheat Engine loads and to expose C# methods to Lua. It is
an independent project and is not affiliated with Cheat Engine.

## Requirements

| Requirement   | Supported version                                                                                                      |
|---------------|------------------------------------------------------------------------------------------------------------------------|
| .NET SDK      | 11.0.101 recommended for new plugins; 10.0.401 or later for net10.0; exactly 11.0.101 for this repository (`global.json`, `rollForward: disable`) |
| .NET runtimes | .NET 11 frameworks for a `net11.0` plugin; .NET 10 frameworks for a `net10.0` plugin                        |
| Cheat Engine  | 7.7                                                                                                                    |
| Platform      | Windows x64                                                                                                            |

**Using the NuGet package on .NET 10?** Keep your existing `net10.0` plugin project.
The repository builds the package with SDK 11.0.101. CI then installs the same package in an isolated
SDK 10.0.405 environment, builds a .NET 10 consumer and runs its generated Lua bindings.
New examples target `net11.0`. NuGet selects the matching assemblies from packages built from `main`.
The published 2.0.2 package contains `net10.0` assets. A `net11.0` project can consume them, but needs a .NET 11 host.

The minimum host for SDK support is Cheat Engine 7.7 x64 loading managed plugins through `hostfxr`.
The qualification harness pins 7.7.0.10621 as the minimum profile and 7.7.3.10978 as the newest profile.
These are exact test targets. SDK runtime support depends on the host's available ABI and Lua capabilities.
For `net11.0`, verify that the host selects .NET 11 and that `dotnet --list-runtimes` lists x64 versions of
`Microsoft.NETCore.App`, `Microsoft.WindowsDesktop.App` and `Microsoft.AspNetCore.App` at 11.0.x.
The setting in `ce.runtimeconfig.json` applies to every managed plugin in that installation. Check the
[host compatibility guide](https://cheatenginenet.github.io/docs/compatibility/) and the
[live-plugin guide](tests/CheatEngine.SDK.LivePlugin/README.md#run-it-in-cheat-engine).

A NativeAOT plugin DLL is not a supported profile: Cheat Engine unloads a plugin with `FreeLibrary`, which .NET does
not support for a NativeAOT library.
See [load profiles and limits](src/CheatEngine.SDK/README.md#load-profiles-and-limits).

## Install

Create a class library and add the package:

```powershell
dotnet new classlib -n MyPlugin -f net11.0
cd MyPlugin
dotnet add package CheatEngine.SDK
```

Set `<PlatformTarget>x64</PlatformTarget>` and `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` in the project file. A
`[LuaFunction]` export needs the explicit unsafe opt-in for its generated registration thunk; the package supplies the
dynamic-loading default and copies its bundled Lua bridge into the plugin output on Windows.

## API compatibility

Both framework targets include XML documentation for IntelliSense. Existing .NET 10 projects can keep their target.
The .NET 11 update introduces no new deprecations. If you see [CESDK7001](analyzers/docs/CESDK7001.md),
replace `PointerSize.FromArchitecture` with `TargetArchitectureObservation.ConfiguredPointerSize` for the
configured width or `TargetArchitectureObservation.Bitness` for the target bitness. The old method remains callable.

## Quick start

Replace the generated class with a plugin class and a Lua-callable method:

```csharp
using CheatEngine.SDK.Annotations.Lua;
using CheatEngine.SDK.Annotations.Plugin;
using CheatEngine.SDK.Hosting.Plugin;
using CheatEngine.SDK.Lua.Registration;
using CheatEngine.SDK.Lua.Runtime;

namespace MyPlugin;

[CheatEnginePlugin("My Plugin")]
public sealed class HelloPlugin : CheatEnginePlugin
{
    private LuaRegistrationLease? _commands;

    protected override void OnEnable()
    {
        using var operation = LuaRuntime.AcquireOperation();
        var registration = Commands.TryRegisterLuaFunctions(operation.State);
        if (!registration.IsSuccess)
        {
            var cleanup = registration.Lease?.ReleaseWithOutcome(operation.State);
            throw new InvalidOperationException(
                $"Cannot register greet ({registration.Kind}, {registration.Failure}). " +
                $"Rollback {registration.Rollback.Kind}, cleanup {cleanup?.Kind}, " +
                $"unconfirmed entries {cleanup?.RemainingCount ?? 0}.");
        }
        _commands = registration.Lease;
    }

    protected override void OnDisable()
    {
        var cleanup = _commands?.ReleaseWithOutcome();
        _commands = null;
        if (cleanup is { RemainingCount: > 0 } or { IsComplete: false })
        {
            System.Diagnostics.Trace.TraceWarning($"Cleanup of greet was incomplete ({cleanup.Value.Kind}).");
        }
    }
}

internal static partial class Commands
{
    [LuaFunction("greet")]
    public static string Greet(string name) => $"Hello, {name}!";
}
```

Build the project, then keep the complete output directory together when loading `MyPlugin.dll` from Cheat Engine's
plugin settings:

```powershell
dotnet build -c Release
```

After enabling the plugin, run `print(greet("world"))` in Cheat Engine's Lua Engine window. For a fuller walkthrough,
start with [Example 01](exemples/01-first-plugin/README.md).

## Build from source

The repository pins the .NET SDK in [`global.json`](global.json). From the repository root:

```powershell
dotnet restore CheatEngine.SDK.slnx --locked-mode
dotnet build CheatEngine.SDK.slnx -c Debug --no-restore
dotnet test --solution CheatEngine.SDK.slnx -c Debug --fail-skips on
dotnet test --solution CheatEngine.SDK.slnx -c Release --fail-skips on
dotnet pack src/CheatEngine.SDK -c Release -o artifacts/nuget
```

Ordinary managed builds use the checked-in Windows x64 Lua bridge, so they do not require a C toolchain. Contributors
changing [`native/cheatengine-sdk-lua-bridge`](native/cheatengine-sdk-lua-bridge/README.md) need xmake and a Windows x64
C toolchain to rebuild it.

## Project layout

| Path                                           | Purpose                                                                         |
|------------------------------------------------|---------------------------------------------------------------------------------|
| [`libs/`](libs/)                               | Layered annotations, ABI, Lua, engine, and hosting libraries.                   |
| [`src/CheatEngine.SDK/`](src/CheatEngine.SDK/) | The `CheatEngine.SDK` NuGet package and consumer build properties.              |
| [`source-generators/`](source-generators/)     | Generated plugin entry-point and Lua-binding components.                        |
| [`analyzers/`](analyzers/)                     | Diagnostics, code fixes, and their documentation.                               |
| [`native/`](native/)                           | The Lua test fixture and bundled Windows x64 Lua protection bridge.             |
| [`tests/`](tests/)                             | Unit tests, benchmarks, shared fixtures, and the live-plugin sample.            |
| [`exemples/`](exemples/)                       | Guides, recipes, and API documentation. The directory name is intentional.      |
| [`eng/`](eng/)                                 | Shared MSBuild configuration (`Directory.Build.*`, central package management). |

## Documentation

- [Examples and recipes](exemples/README.md)
- [API guide](exemples/api/README.md)
- [Diagnostic reference](analyzers/docs/README.md)
- [Live-plugin guide](tests/CheatEngine.SDK.LivePlugin/README.md)
- [Contributing guide](CONTRIBUTING.md)

## License

[MIT](LICENSE). Cheat Engine is licensed separately. The Lua DLL retained under [
`native/cheat-engine`](native/cheat-engine/README.md) is a test fixture under Cheat Engine's terms and is not included
in the NuGet package.
