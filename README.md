<div align="center">

# CheatEngine.SDK

Build C# plugins for Cheat Engine 7.7 on Windows x64.

[![CI](https://img.shields.io/github/actions/workflow/status/CheatEngineNet/CheatEngine.SDK/main-ci.yml?branch=main&style=flat-square&logo=githubactions&logoColor=white&label=CI)](https://github.com/CheatEngineNet/CheatEngine.SDK/actions/workflows/main-ci.yml)
[![NuGet](https://img.shields.io/nuget/vpre/CheatEngine.SDK?style=flat-square&logo=nuget&logoColor=white&label=NuGet)](https://www.nuget.org/packages/CheatEngine.SDK)

[Documentation](https://cheatenginenet.github.io/docs/sdk/) · [First plugin](#quick-start) · [Samples](samples/README.md) · [Diagnostics](analyzers/docs/README.md) · [Changelog](CHANGELOG.md)

</div>

CheatEngine.SDK generates the plugin entry point, binds C# methods to Lua and exposes typed host APIs.
Use it directly when you need control over the Lua stack or plugin lifecycle.
For dependency injection and activation-scoped services, start with [CheatEngine.Client](https://github.com/CheatEngineNet/CheatEngine.Client).
This is an independent project with no affiliation to Cheat Engine.

Explore [record diagnostics and named scans](src/CheatEngine.SDK.Engine/README.md#records-and-table-attachments),
[symbol and instruction inspection](src/CheatEngine.SDK.Engine/README.md#symbol-and-instruction-inspection),
[local debugging](src/CheatEngine.SDK.Engine/README.md#own-a-local-debugger-session) and
[plugin callbacks](src/CheatEngine.SDK.Engine/README.md#timers-shortcuts-and-record-notifications).

The current source also supports [read-only structure inspection](src/CheatEngine.SDK.Engine/README.md#inspect-a-structure).
This API is newer than SDK 3.0.0. See the [roadmap](ROADMAP.md) for what has been tested and what still needs release evidence.

## Requirements

Use a managed Cheat Engine 7.7 x64 host with `hostfxr`.
Choose the project target that matches the host.

| Plugin target | Build SDK | Host runtimes |
| --- | --- | --- |
| `net11.0` (default) | 11.0.101 | 11.0.1 or a newer 11.0.x patch |
| `net10.0` | 10.0.401 or later in the 10.x line | 10.0.x |

Check `dotnet --list-runtimes` for the x64 .NET, Windows Desktop and ASP.NET Core frameworks.
[`ce.runtimeconfig.json`](https://cheatenginenet.github.io/docs/compatibility/#check-the-host) selects the runtime for **every** managed plugin in the installation.
Use the [managed plugin profile](src/CheatEngine.SDK/README.md#load-profiles-and-limits).
A Native AOT library cannot safely follow the host's unload lifecycle.

## Install

Install [CheatEngine.SDK 3.0.0](https://www.nuget.org/packages/CheatEngine.SDK/3.0.0) from NuGet.
**Upgrading from SDK 2?** Accept a `PluginContext` in both lifecycle overrides and rebuild your plugin.
The [migration guide](MIGRATION.md) shows both signatures and the cleanup sequence.

Create an x64 class library. For a .NET 10 host, substitute `net10.0` in the first command.

```powershell
dotnet new classlib -n MyPlugin -f net11.0
Set-Location MyPlugin
dotnet add package CheatEngine.SDK --version 3.0.0
```

Add the following settings inside the existing `PropertyGroup` in `MyPlugin.csproj`.
The generated Lua registration code needs the unsafe opt-in.

```xml
<PlatformTarget>x64</PlatformTarget>
<AllowUnsafeBlocks>true</AllowUnsafeBlocks>
```

## Quick start

Create a `greet` command you can call without selecting a target process.
Replace `Class1.cs` with the complete example below.

<details>
<summary><strong>MyPlugin.cs</strong> &nbsp; Register a Lua function and release it on disable</summary>

```csharp
using CheatEngine.SDK.Annotations.Lua;
using CheatEngine.SDK.Annotations.Plugin;
using CheatEngine.SDK.Hosting.Context;
using CheatEngine.SDK.Hosting.Plugin;
using CheatEngine.SDK.Lua.Registration;
using CheatEngine.SDK.Lua.Runtime;

namespace MyPlugin;

[CheatEnginePlugin("My Plugin")]
public sealed class HelloPlugin : CheatEnginePlugin
{
    private LuaRegistrationLease? _commands;

    protected override void OnEnable(PluginContext context)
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

    protected override void OnDisable(PluginContext context)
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

</details>

1. Run `dotnet build -c Release`.
2. Keep the whole output directory together. In **Edit > Settings > Plugins**, add `MyPlugin.dll` from `bin/Release/net11.0/` and enable it.
3. In the Lua Engine window, run `print(greet("world"))`. You should see `Hello, world!`.

[Follow the walkthrough](samples/01-first-plugin/README.md) · [Explore the API](samples/api/README.md) · [Troubleshoot loading](tests/CheatEngine.SDK.LivePlugin/README.md#run-it-in-cheat-engine)

## API compatibility

Packages built from source contain .NET 11 and .NET 10 assemblies with IntelliSense XML.
SDK 3 passes the current plugin context directly to both lifecycle callbacks.
Update both overrides and rebuild. Your plugin can keep its current target framework.

[CESDK7001](analyzers/docs/CESDK7001.md) flags `PointerSize.FromArchitecture`, which remains callable.
Use `TargetArchitectureObservation.ConfiguredPointerSize` for the configured width or `TargetArchitectureObservation.Bitness` for target bitness.

## Build from source

The checkout pins SDK 11.0.101 in [global.json](global.json).
Install SDK 10.0.405 alongside it for the compatibility checks.
The [contributor guide](CONTRIBUTING.md) covers the native bridge and locked restores.

```powershell
dotnet restore CheatEngine.SDK.slnx --locked-mode
dotnet build CheatEngine.SDK.slnx -c Release --no-restore
dotnet test --solution CheatEngine.SDK.slnx -c Release --no-build --fail-skips on
dotnet pack src/CheatEngine.SDK -c Release --no-build -o artifacts/nuget
```

## Project layout

| Directory | Responsibility |
| --- | --- |
| [src](src/) | [NuGet package](src/CheatEngine.SDK/README.md), runtime libraries, analyzers, code fixes and source generators |
| [analyzers](analyzers/) | Diagnostic reference |
| [native](native/) | Lua test fixture and bundled protection bridge |
| [tests](tests/) | Unit tests, package consumers and host fixtures |
| [eng](eng/) | Shared build settings and lock maintenance |

## Documentation

[SDK tutorials](https://cheatenginenet.github.io/docs/sdk/) · [Host profiles](tests/CheatEngine.SDK.LiveProbe/README.md#safety-boundary) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

## License

[MIT](LICENSE). Cheat Engine is licensed separately.
The [Lua test fixture](native/cheat-engine/README.md) is covered by Cheat Engine's terms and excluded from NuGet.
