# Move a plugin from SDK 2 to SDK 3

**Rebuild every plugin that derives from `CheatEnginePlugin`.** SDK 3 changes the two abstract lifecycle methods.
A plugin binary compiled against SDK 2 cannot override the new methods. Keep your existing deployment together until
you have rebuilt and tested the replacement. For a Client plugin, use Client 2 with SDK 3 and follow
[Client's guide](https://github.com/CheatEngineNet/CheatEngine.Client/blob/main/MIGRATION.md).

## 1. Pick a runtime and package

To test SDK 3 before publication, run these commands from the SDK checkout with .NET SDK 11.0.101.
The version override creates a local test package. It does not publish to NuGet.

```powershell
dotnet restore CheatEngine.SDK.slnx --locked-mode
dotnet pack src/CheatEngine.SDK -c Release --no-restore -p:MinVerVersionOverride=3.0.0 -o artifacts/preview
$feed = (Resolve-Path artifacts/preview).Path
```

In a separate plugin checkout, set `$feed` to that absolute path. Use an isolated cache to avoid conflicts with
a future published package of the same version.

```powershell
$env:NUGET_PACKAGES = Join-Path ([IO.Directory]::CreateTempSubdirectory()).FullName 'packages'
dotnet add package CheatEngine.SDK --version 3.0.0 --no-restore
dotnet restore -p:RestoreAdditionalProjectSources=$feed
```

Use a direct package reference so you get the entry point, analyzers, Lua generator and native bridge.
Use `net11.0` for a .NET 11 host. Keep `net10.0` for a .NET 10 host. The SDK major and the .NET version are
independent. Keep the Windows x64 platform and any existing unsafe opt-in for generated Lua functions.

## 2. Accept the context in both overrides

In SDK 2 a plugin read the current host state from the inherited `Context` property.

```csharp
protected override void OnEnable() => Start(Context);
protected override void OnDisable() => Stop(Context);
```

In SDK 3, import `CheatEngine.SDK.Hosting.Context` and take the argument that the host provides.

```csharp
protected override void OnEnable(PluginContext context) => Start(context);
protected override void OnDisable(PluginContext context) => Stop(context);
```

Here `Start` and `Stop` represent your existing helpers. Keep your plugin attribute, parameterless constructor
and generated entry point. Pass the argument to helpers that need it. The inherited property remains available
to code outside these callbacks.

| Event | What your plugin can rely on | Your responsibility |
| --- | --- | --- |
| Enable | The host has attached Lua and created a new context. | Start work and retain only resources owned by this enable. |
| Failed enable | The host detaches after the callback throws. It will not call your disable hook for this attempt. | Undo partial registration and release any acquired resources before throwing. |
| Disable | The same context arrives with its shutdown token cancelled. Lua is still attached during cleanup. | Stop work and release handles on the host thread before returning. |
| Re-enable | The plugin instance may survive. The prior context is stale. | Create fresh resources. Do not reuse the previous Lua state or registration. |

## 3. Rebuild and verify Lua exports

After changing both overrides, build the plugin against the package restored in step 1.

```powershell
dotnet build -c Release --no-restore
```

The [complete greeting plugin](README.md#quick-start) demonstrates direct Lua access. Keep the lease returned
by `TryRegisterLuaFunctions`. On failure, check the rollback outcome and release any remaining lease. On disable,
check `ReleaseWithOutcome()` if you need to report incomplete cleanup. A lease removes only globals it still owns.

Deploy the complete Release output directory and enable the plugin in a matching host. From the Lua
window, run `print(greet("Ada"))`. Expect `Hello, Ada!`. Disable the plugin and check that its function is gone.
Enable it again and repeat the call. If another plugin replaced the function, its replacement must survive disable.

## API review

| Area | Upgrade impact |
| --- | --- |
| Hosting and plugin factory | Update the two overrides. Keep the factory and constructor signatures. |
| Lua, Lua interop and binding generator | The direct stack API and generated function signatures stay available. Registration cleanup reuses the original name and tracks only the affected entries during rollback. |
| ABI, annotations and native bridge | Keep existing entry point attributes and native calling conventions. |
| Engine operations and values | Keep existing typed APIs for runtime, tables, symbols and host observations. |
| Analyzers and entry point generator | Use the SDK 3 package for the compiler assets as well as the runtime. Rebuild generated code rather than copying old outputs. |
