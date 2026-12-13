using System.Globalization;
using System.Text;

namespace CheatEngine.SDK.Tests.Infrastructure;

/// <summary>
///     A minimal, disposable plugin project scaffolded on disk that references the packed <c>CheatEngine.SDK</c> package
///     from a
///     local, offline feed: everything a real plugin author's project would be, and nothing this repository's own
///     build gates (warnings as errors, analyzers, <c>Directory.Build.props</c>) that a plugin author never opts into.
/// </summary>
internal sealed class ThrowawayConsumer
{
	private const string PluginSource = """
	                                    using CheatEngine.SDK.Annotations.Plugin;
	                                    using CheatEngine.SDK.Hosting.Context;
	                                    using CheatEngine.SDK.Hosting.Plugin;

	                                    namespace ThrowawayPlugin;

	                                    [CheatEnginePlugin("Throwaway consumer plugin")]
	                                    public sealed class Plugin : CheatEnginePlugin
	                                    {
	                                        protected override void OnEnable(PluginContext context)
	                                        {
	                                        }

	                                        protected override void OnDisable(PluginContext context)
	                                        {
	                                        }
	                                    }
	                                    """;

	private const string LuaFunctionSource = """
	                                         using CheatEngine.SDK.Annotations.Lua;
	                                         using CheatEngine.SDK.Lua.Registration;
	                                         using CheatEngine.SDK.Lua.State;

	                                         namespace ThrowawayPlugin;

	                                         internal static partial class Functions
	                                         {
	                                             [LuaFunction("throwaway_ping")]
	                                             public static long Ping() => 1;

	                                             // Compile the generated lease surface from the freshly packed package.
	                                             // This method is intentionally not a lifecycle recipe and is never invoked here.
	                                             public static void CompileLeaseConsumer(LuaState state)
	                                             {
	                                                 LuaRegistrationResult registration = TryRegisterLuaFunctions(state,
	                                                     LuaRegistrationCollisionPolicy.RejectExisting);
	                                                 registration.Lease?.Dispose();
	                                             }
	                                         }
	                                         """;

	// This is a standalone native-Lua proof, not a Cheat Engine host integration. It binds only the fixture-provided
	// Lua 5.3 module, creates one state it owns and supplies that state through a short-lived SDK runtime binding so
	// generated [LuaGlobal] bodies and ownership-aware generated [LuaFunction] registration both run for real.
	private const string RuntimeProgramSource = """"
	                                            using System;
	                                            using System.Runtime.CompilerServices;
	                                            using System.Runtime.InteropServices;
	                                            using CheatEngine.SDK.Annotations.Lua;
	                                            using CheatEngine.SDK.Lua.Calls;
	                                            using CheatEngine.SDK.Lua.Interop.Api;
	                                            using CheatEngine.SDK.Lua.Interop.Types;
	                                            using CheatEngine.SDK.Lua.Marshalling;
	                                            using CheatEngine.SDK.Lua.Registration;
	                                            using CheatEngine.SDK.Lua.Runtime;
	                                            using CheatEngine.SDK.Lua.State;

	                                            namespace ThrowawayRuntime;

	                                            internal readonly struct FixtureToken<T>
	                                            {
	                                                public FixtureToken(long value)
	                                                {
	                                                    Value = value;
	                                                }

	                                                public long Value { get; }
	                                            }

	                                            internal readonly struct FixtureTokenMarshaller<T> : ILuaMarshaller<FixtureToken<T>>
	                                            {
	                                                public static void Push(LuaState state, FixtureToken<T> value)
	                                                {
	                                                    state.PushInteger(value.Value);
	                                                }

	                                                public static bool TryRead(LuaState state, int index, out FixtureToken<T> value)
	                                                {
	                                                    if (state.TryReadInteger(index, out var number))
	                                                    {
	                                                        value = new FixtureToken<T>(number);
	                                                        return true;
	                                                    }

	                                                    value = default;
	                                                    return false;
	                                                }
	                                            }

	                                            internal static partial class GeneratedGlobals
	                                            {
	                                                [LuaGlobal("sdk022_increment")]
	                                                public static partial LuaOperationStatus TryIncrement(
	                                                    LuaState state,
	                                                    [LuaMarshaller(typeof(FixtureTokenMarshaller<int>))] FixtureToken<int> value,
	                                                    [LuaMarshaller(typeof(FixtureTokenMarshaller<int>))] out FixtureToken<int> result);

	                                                [LuaGlobal("sdk022_fail")]
	                                                public static partial LuaOperationStatus TryFail(LuaState state);
	                                            }

	                                            internal static partial class GeneratedFunctions
	                                            {
	                                                [LuaFunction("sdk022_callback")]
	                                                [return: LuaMarshaller(typeof(FixtureTokenMarshaller<int>))]
	                                                public static FixtureToken<int> Increment(
	                                                    [LuaMarshaller(typeof(FixtureTokenMarshaller<int>))] FixtureToken<int> value)
	                                                {
	                                                    return new FixtureToken<int>(value.Value + 1);
	                                                }
	                                            }

	                                            internal static unsafe class Program
	                                            {
	                                                private static nint s_state;

	                                                public static int Main(string[] args)
	                                                {
	                                                    if (args.Length != 1)
	                                                    {
	                                                        Console.Error.WriteLine("Expected exactly one Lua 5.3 DLL path.");
	                                                        return 64;
	                                                    }

	                                                    try
	                                                    {
	                                                        Run(args[0]);
	                                                        return 0;
	                                                    }
	                                                    catch (Exception exception)
	                                                    {
	                                                        Console.Error.WriteLine(exception);
	                                                        return 1;
	                                                    }
	                                                }

	                                                private static void Run(string luaLibraryPath)
	                                                {
	                                                    ArgumentException.ThrowIfNullOrWhiteSpace(luaLibraryPath);

	                                                    // LuaApi retains raw function pointers for the process lifetime, so this loaded fixture module
	                                                    // intentionally remains loaded until process exit.
	                                                    LuaApi.Initialize(NativeLibrary.Load(luaLibraryPath));
	                                                    lua_State* statePointer = LuaApi.luaL_newstate();
	                                                    if (statePointer is null)
	                                                        throw new InvalidOperationException("The Lua fixture could not create a state.");

	                                                    try
	                                                    {
	                                                        LuaApi.luaL_openlibs(statePointer);
	                                                        LuaState state = new((nint)statePointer);
	                                                        s_state = state.Handle;
	                                                        delegate* unmanaged[Stdcall]<void*> stateProvider = &ProvideState;
	                                                        LuaHostBinding binding = new((nint)stateProvider, 0,
	                                                            Environment.CurrentManagedThreadId);
	                                                        LuaRuntime.Attach(in binding);
	                                                        try
	                                                        {
	                                                            VerifyGeneratedBindings(state);
	                                                        }
	                                                        finally
	                                                        {
	                                                            LuaRuntime.Detach();
	                                                            s_state = 0;
	                                                        }
	                                                    }
	                                                    finally
	                                                    {
	                                                        LuaApi.lua_close(statePointer);
	                                                    }
	                                                }

	                                                private static void VerifyGeneratedBindings(LuaState state)
	                                                {
	                                                    Execute(state, """
	                                                                   function sdk022_increment(value)
	                                                                     return value + 1
	                                                                   end
	                                                                   function sdk022_fail()
	                                                                     error("sdk-022 fixture failure")
	                                                                   end
	                                                                   sdk022_callback = function(value)
	                                                                     return -1
	                                                                   end
	                                                                   """u8);

	                                                    LuaOperationStatus global = GeneratedGlobals.TryIncrement(state,
	                                                        new FixtureToken<int>(41), out var globalResult);
	                                                    if (!global.IsSuccess || globalResult.Value != 42)
	                                                        throw new InvalidOperationException("The generated Lua global did not marshal its generic token.");
	                                                    Console.WriteLine("SDK-022-RUNTIME-GLOBAL-MARSHALLER");

	                                                    LuaRegistrationResult collision = GeneratedFunctions.TryRegisterLuaFunctions(state,
	                                                        LuaRegistrationCollisionPolicy.RejectExisting);
	                                                    if (collision.Kind != LuaRegistrationResultKind.Collision || collision.Lease is not null)
	                                                        throw new InvalidOperationException("Generated registration did not reject the existing callback global.");

	                                                    LuaRegistrationResult registration = GeneratedFunctions.TryRegisterLuaFunctions(state,
	                                                        LuaRegistrationCollisionPolicy.ReplaceExisting);
	                                                    LuaRegistrationLease lease = registration.Lease
	                                                        ?? throw new InvalidOperationException("Generated registration did not return its ownership lease.");
	                                                    if (!registration.IsSuccess)
	                                                        throw new InvalidOperationException("Generated registration did not replace the callback global.");

	                                                    if (ExecuteForInteger(state, "return sdk022_callback(41)"u8) != 42)
	                                                        throw new InvalidOperationException("The generated Lua callback did not marshal its generic token.");
	                                                    Console.WriteLine("SDK-022-RUNTIME-CALLBACK-MARSHALLER");

	                                                    LuaRegistrationReleaseOutcome released = lease.ReleaseWithOutcome(state);
	                                                    if (released.Kind != LuaRegistrationReleaseKind.Released || released.RestoredCount != 1 ||
	                                                        ExecuteForInteger(state, "return sdk022_callback(41)"u8) != -1)
	                                                        throw new InvalidOperationException("The generated registration lease did not restore the prior callback.");
	                                                    Console.WriteLine("SDK-022-RUNTIME-COLLISION-LEASE");

	                                                    LuaOperationStatus failure = GeneratedGlobals.TryFail(state);
	                                                    if (failure.Kind != LuaOperationStatusKind.LuaFailure || failure.LuaStatus != LuaStatus.RuntimeError)
	                                                        throw new InvalidOperationException("The generated Lua global did not preserve the runtime-error status.");
	                                                    Console.WriteLine("SDK-022-RUNTIME-LUA-RUNTIME-ERROR");
	                                                    Console.WriteLine("SDK-022-RUNTIME-PROOF");
	                                                }

	                                                private static void Execute(LuaState state, ReadOnlySpan<byte> source)
	                                                {
	                                                    using LuaFrame frame = new(state);
	                                                    LuaStatus status = state.TryExecute(source, 0, "=sdk022-runtime"u8);
	                                                    if (!status.IsOk)
	                                                        throw new InvalidOperationException("The Lua fixture setup failed with " + status + ".");
	                                                }

	                                                private static long ExecuteForInteger(LuaState state, ReadOnlySpan<byte> source)
	                                                {
	                                                    using LuaFrame frame = new(state);
	                                                    LuaStatus status = state.TryExecute(source, 1, "=sdk022-runtime"u8);
	                                                    if (!status.IsOk || !state.TryReadInteger(-1, out var value))
	                                                        throw new InvalidOperationException("The Lua fixture did not return the expected integer.");

	                                                    return value;
	                                                }

	                                                [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
	                                                private static void* ProvideState()
	                                                {
	                                                    return (void*)s_state;
	                                                }
	                                            }
	                                            """";

	private const string AotProgramSource = """
	                                        using System;
	                                        using System.Runtime.CompilerServices;
	                                        using System.Runtime.InteropServices;
	                                        using CheatEngine.SDK.Annotations.Lua;
	                                        using CheatEngine.SDK.Lua.Calls;
	                                        using CheatEngine.SDK.Lua.Interop.Api;
	                                        using CheatEngine.SDK.Lua.Interop.Types;
	                                        using CheatEngine.SDK.Lua.Marshalling;
	                                        using CheatEngine.SDK.Lua.Runtime;
	                                        using CheatEngine.SDK.Lua.State;

	                                        namespace ThrowawayAot;

	                                        internal static partial class GeneratedAotBinding
	                                        {
	                                            [LuaGlobal("sdk022_aot_probe")]
	                                            public static partial LuaOperationStatus TryProbe(LuaState state);

	                                            // The optional and variadic shapes: their emitted code must publish with no IL2xxx/IL3xxx warning.
	                                            [LuaGlobal("sdk022_aot_optional")]
	                                            public static partial LuaOperationStatus TryOptional(LuaState state, int first, LuaOptional<int> second,
	                                                out LuaOptional<long> sum);

	                                            [LuaGlobal("sdk022_aot_sequence")]
	                                            public static partial LuaOperationStatus TrySequence(LuaState state, int count, Span<long> values,
	                                                out int valueCount);
	                                        }

	                                        // This is a standalone native-Lua probe. It uses the test fixture's Lua 5.3 DLL,
	                                        // not a Cheat Engine host, and executes the generated binding before reporting success.
	                                        internal static unsafe class Program
	                                        {
	                                            private static nint s_state;

	                                            public static int Main(string[] args)
	                                            {
	                                                if (args.Length != 1)
	                                                {
	                                                    Console.Error.WriteLine("Expected exactly one Lua 5.3 DLL path.");
	                                                    return 64;
	                                                }

	                                                try
	                                                {
	                                                    Run(args[0]);
	                                                    Console.WriteLine("SDK-022-AOT-GENERATED-BINDING");
	                                                    Console.WriteLine("SDK-022-AOT-STANDALONE");
	                                                    Console.WriteLine("SDK-022-AOT-NO-CE-HOST");
	                                                    return 0;
	                                                }
	                                                catch (Exception exception)
	                                                {
	                                                    Console.Error.WriteLine(exception);
	                                                    return 1;
	                                                }
	                                            }

	                                            private static void Run(string luaLibraryPath)
	                                            {
	                                                ArgumentException.ThrowIfNullOrWhiteSpace(luaLibraryPath);
	                                                LuaApi.Initialize(NativeLibrary.Load(luaLibraryPath));
	                                                lua_State* statePointer = LuaApi.luaL_newstate();
	                                                if (statePointer is null)
	                                                    throw new InvalidOperationException("The Lua fixture could not create a state.");

	                                                try
	                                                {
	                                                    LuaApi.luaL_openlibs(statePointer);
	                                                    LuaState state = new((nint)statePointer);
	                                                    s_state = state.Handle;
	                                                    delegate* unmanaged[Stdcall]<void*> stateProvider = &ProvideState;
	                                                    LuaHostBinding binding = new((nint)stateProvider, 0,
	                                                        Environment.CurrentManagedThreadId);
	                                                    LuaRuntime.Attach(in binding);
	                                                    try
	                                                    {
	                                                        using LuaFrame frame = new(state);
	                                                        LuaStatus setup = state.TryExecute(
	                                                            "sdk022_aot_probe_invocations = 0; function sdk022_aot_probe() sdk022_aot_probe_invocations = sdk022_aot_probe_invocations + 1 end"u8,
	                                                            0, "=sdk022-aot"u8);
	                                                        if (!setup.IsOk)
	                                                            throw new InvalidOperationException("The Lua fixture setup failed with " + setup + ".");

	                                                        LuaOperationStatus probe = GeneratedAotBinding.TryProbe(state);
	                                                        if (!probe.IsSuccess)
	                                                            throw new InvalidOperationException("The generated AOT binding failed with " + probe.Kind + ".");

	                                                        LuaStatus invocationCount = state.TryExecute(
	                                                            "assert(sdk022_aot_probe_invocations == 1, 'GeneratedAotBinding.TryProbe did not invoke the Lua probe exactly once.')"u8,
	                                                            0, "=sdk022-aot-assertion"u8);
	                                                        if (!invocationCount.IsOk)
	                                                            throw new InvalidOperationException("The generated AOT binding invocation assertion failed with " + invocationCount + ".");

	                                                        RunOptionalAndVariadicShapes(state);
	                                                    }
	                                                    finally
	                                                    {
	                                                        LuaRuntime.Detach();
	                                                        s_state = 0;
	                                                    }
	                                                }
	                                                finally
	                                                {
	                                                    LuaApi.lua_close(statePointer);
	                                                }
	                                            }

	                                            private static void RunOptionalAndVariadicShapes(LuaState state)
	                                            {
	                                                LuaStatus setup = state.TryExecute(
	                                                    "function sdk022_aot_optional(first, second) if second == nil then return end return first + second end function sdk022_aot_sequence(n) local t = {} for i = 1, n do t[i] = i * 3 end return table.unpack(t, 1, n) end"u8,
	                                                    0, "=sdk022-aot-shapes"u8);
	                                                if (!setup.IsOk)
	                                                    throw new InvalidOperationException("The Lua fixture shape setup failed with " + setup + ".");

	                                                if (!GeneratedAotBinding.TryOptional(state, 40, LuaOptional.Of(2), out LuaOptional<long> sum).IsSuccess || sum != LuaOptional.Of(42L))
	                                                    throw new InvalidOperationException("The generated optional binding returned " + sum + " instead of 42.");

	                                                if (!GeneratedAotBinding.TryOptional(state, 1, default, out LuaOptional<long> none).IsSuccess || !none.IsOmitted)
	                                                    throw new InvalidOperationException("The generated optional binding did not report zero results as omitted.");

	                                                Span<long> values = stackalloc long[4];
	                                                if (!GeneratedAotBinding.TrySequence(state, 3, values, out int count).IsSuccess || count != 3 || values[0] != 3 || values[2] != 9)
	                                                    throw new InvalidOperationException("The generated variadic binding returned " + count + " values.");

	                                                if (GeneratedAotBinding.TrySequence(state, 5, values, out int needed).Kind != LuaOperationStatusKind.ResultCapacityExceeded || needed != 5)
	                                                    throw new InvalidOperationException("The generated variadic binding accepted more values than its capacity.");
	                                            }

	                                            [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
	                                            private static void* ProvideState()
	                                            {
	                                                return (void*)s_state;
	                                            }
	                                        }
	                                        """;

	private const string DuplicateLuaFunctionProgramSource = """
	                                                         using CheatEngine.SDK.Annotations.Lua;

	                                                         namespace ThrowawayDuplicate;

	                                                         internal static partial class DuplicateFunctions
	                                                         {
	                                                             [LuaFunction("sdk022_duplicate")]
	                                                             public static int First() => 1;

	                                                             [LuaFunction("sdk022_duplicate")]
	                                                             public static int Second() => 2;
	                                                         }

	                                                         internal static class Program
	                                                         {
	                                                             public static int Main() => 0;
	                                                         }
	                                                         """;

	private const string LegacyAobSource = """
	                                       using CheatEngine.SDK.Engine.Objects;
	                                       using CheatEngine.SDK.Engine.Scanning.Aob;

	                                       namespace ThrowawayPlugin;

	                                       internal static class LegacyAobConsumer
	                                       {
	                                           internal static void CompileOnly()
	                                           {
	                                               if (AobScanner.TryScan("90", out Owned<StringList>? defaultResults))
	                                                   defaultResults.Dispose();

	                                               if (AobScanner.TryScan("90", AobScanOptions.Default,
	                                                       out Owned<StringList>? configuredResults))
	                                                   configuredResults.Dispose();
	                                           }
	                                       }
	                                       """;

	private const string TargetBoundAllocationSource = """
	                                                   using CheatEngine.SDK.Engine.Allocation;
	                                                   using CheatEngine.SDK.Engine.Errors;
	                                                   using CheatEngine.SDK.Engine.Targets;
	                                                   using CheatEngine.SDK.Engine.Values;
	                                                   using CheatEngine.SDK.Lua.Calls;

	                                                   namespace ThrowawayPlugin;

	                                                   internal sealed class TargetBoundAllocationBackend : ITargetBoundMemoryAllocationOperations
	                                                   {
	                                                       public TargetMemoryAllocationOutcome AllocateBoundWithOutcome(
	                                                           TargetAllocationRequest request, out TargetProcessIncarnation incarnation,
	                                                           out TargetSelectionObservation observation)
	                                                       {
	                                                           observation = TargetSelection.ObserveCurrent();
	                                                           incarnation = observation.Incarnation.GetValueOrDefault();
	                                                           return TargetMemoryAllocationOutcome.Failed(observation.IsQualified
	                                                               ? TargetMemoryOperationOutcome.Failed(
	                                                                   EngineFailureKind.ExpectedOperationFailure)
	                                                               : CreateObservationFailure(observation));
	                                                       }

	                                                       public bool TryDeallocateBound(TargetProcessIncarnation expected, Address address,
	                                                           TargetAllocationSize size, out TargetIdentityCheck targetCheck)
	                                                       {
	                                                           var outcome = DeallocateBoundWithOutcome(expected, address, size, out targetCheck);
	                                                           return targetCheck.IsCurrent && outcome.IsSuccess;
	                                                       }

	                                                       public TargetMemoryOperationOutcome DeallocateBoundWithOutcome(
	                                                           TargetProcessIncarnation expected, Address address, TargetAllocationSize size,
	                                                           out TargetIdentityCheck targetCheck)
	                                                       {
	                                                           targetCheck = TargetSelection.ValidateCurrent(expected);
	                                                           return targetCheck.IsCurrent
	                                                               ? TargetMemoryOperationOutcome.Succeeded()
	                                                               : CreateTargetCheckFailure(targetCheck);
	                                                       }

	                                                       private static TargetMemoryOperationOutcome CreateObservationFailure(
	                                                           TargetSelectionObservation observation)
	                                                       {
	                                                           return observation.Status == TargetSelectionObservationStatus.LuaFailure
	                                                               ? TargetMemoryOperationOutcome.Failed(
	                                                                   EngineFailureKind.ProtectedLuaFailure, LuaStatus.RuntimeError)
	                                                               : TargetMemoryOperationOutcome.Failed(
	                                                                   EngineFailureKind.TargetIdentityUnavailable);
	                                                       }

	                                                       private static TargetMemoryOperationOutcome CreateTargetCheckFailure(
	                                                           TargetIdentityCheck targetCheck)
	                                                       {
	                                                           return targetCheck.Kind is TargetIdentityCheckKind.TargetChanged
	                                                               or TargetIdentityCheckKind.ProcessReused
	                                                               ? TargetMemoryOperationOutcome.Failed(
	                                                                   EngineFailureKind.TargetIdentityMismatch)
	                                                               : TargetMemoryOperationOutcome.Failed(
	                                                                   EngineFailureKind.TargetIdentityUnavailable);
	                                                       }
	                                                   }
	                                                   """;

	private const string RecordAndSymbolContractSource = """
	                                                     using CheatEngine.SDK.Engine.AddressList;
	                                                     using CheatEngine.SDK.Engine.Inspection;
	                                                     using CheatEngine.SDK.Engine.Values;

	                                                     namespace ThrowawayPlugin;

	                                                     internal static class RecordAndSymbolContractConsumer
	                                                     {
	                                                         internal static void CompileOnly()
	                                                         {
	                                                             MemoryRecordId record = new(17);
	                                                             _ = AddressListMutations.Delete(record);
	                                                             _ = AddressListMutations.SetParent(record, parentId: null);
	                                                             SymbolRegistrationAcquireOutcome acquired = SymbolRegistry.TryRegisterOwned(
	                                                                 new SymbolName("throwaway_symbol"), new Address(0x140001000));
	                                                             if (acquired.Lease is SymbolRegistrationLease lease)
	                                                                 _ = lease.Release();
	                                                         }
	                                                     }
	                                                     """;

	private const string ValueScanSource = """
	                                       using System;
	                                       using CheatEngine.SDK.Engine.Scanning.Values;

	                                       namespace ThrowawayPlugin;

	                                       internal static class ValueScanConsumer
	                                       {
	                                           internal static MemoryScanCreationStatus Create(out MemoryScanSession? session)
	                                           {
	                                               return MemoryScanSessions.TryCreateDetailed(out session);
	                                           }

	                                           internal static MemoryScanMaterializationStatus Copy(MemoryScanSession session,
	                                               Span<MemoryScanResult> destination, out ulong totalCount, out int written)
	                                           {
	                                               return session.TryCopyResults(destination, out totalCount, out written);
	                                           }
	                                       }
	                                       """;

	private ThrowawayConsumer(string directory, string projectPath, string assemblyPath)
	{
		Directory = directory;
		ProjectPath = projectPath;
		AssemblyPath = assemblyPath;
	}

	/// <summary>The consumer project's own directory.</summary>
	public string Directory
	{
		get;
	}

	/// <summary>Full path of the generated <c>.csproj</c>.</summary>
	public string ProjectPath
	{
		get;
	}

	/// <summary>
	///     Where a Release build places the compiled plugin assembly. Only valid after <see cref="BuildAsync" /> has
	///     succeeded.
	/// </summary>
	public string AssemblyPath
	{
		get;
	}

	/// <summary>The dotnet host used for this consumer.</summary>
	public string DotnetExecutable { get; set; } = "dotnet";

	/// <summary>The native protection bridge copied beside the built plugin.</summary>
	public string NativeBridgePath =>
		Path.Combine(Path.GetDirectoryName(AssemblyPath)!, "cheatengine-sdk-lua-bridge.dll");

	/// <summary>
	///     Scaffolds a project named <paramref name="name" /> under <paramref name="parentDirectory" />: an
	///     net10.0 class library with one <c>PackageReference</c> to <c>CheatEngine.SDK</c>. Its generated
	///     <c>NuGet.Config</c> maps that exact package identity to <paramref name="localFeedDirectory" /> while retaining
	///     nuget.org for other package identities. The project has one minimal but valid plugin class and the optional
	///     <see cref="CreateOptions.ExtraProperties" /> additions to its single <c>PropertyGroup</c>. When
	///     <see cref="CreateOptions.IncludeLuaFunction" /> is <see langword="true" />, the project also declares one
	///     valid <c>[LuaFunction]</c> export. When <see cref="CreateOptions.IncludeLegacyAobConsumer" /> is
	///     <see langword="true" />, it compiles both historical <c>AobScanner.TryScan</c> overloads against the packed
	///     SDK. When <see cref="CreateOptions.IncludeTargetBoundAllocationConsumer" /> is <see langword="true" />, it compiles
	///     an
	///     independent implementation of the target-bound allocation backend seam against that package. When
	///     <see cref="CreateOptions.IncludeRecordAndSymbolContract" /> is <see langword="true" />, it compiles the
	///     SDK-021 typed mutation and coordinated-symbol surfaces without accessing raw CE handles.
	///     When <see cref="CreateOptions.IncludeValueScanConsumer" /> is <see langword="true" />, it compiles the
	///     value-scan factory and bounded-copy APIs against the same packed SDK. The
	///     <see cref="CreateOptions.PlatformTarget" /> property defaults to x64 and may be <see langword="null" />.
	/// </summary>
	public static ThrowawayConsumer Create(string parentDirectory, string name, string cheatEngineSdkVersion,
		string localFeedDirectory, CreateOptions? options = null)
	{
		options ??= new CreateOptions();
		string directory = Path.Combine(parentDirectory, name);
		System.IO.Directory.CreateDirectory(directory);

		string projectPath = Path.Combine(directory, $"{name}.csproj");
		string platformTargetProperty = options.PlatformTarget is null
			? ""
			: $"    <PlatformTarget>{options.PlatformTarget}</PlatformTarget>\n";
		File.WriteAllText(projectPath, $"""
		                                <Project Sdk="Microsoft.NET.Sdk">
		                                  <PropertyGroup>
		                                    <TargetFramework>net10.0</TargetFramework>
		                                    <!-- The packaged target accepts an unset PlatformTarget, AnyCPU or x64; this ordinary scaffold defaults to x64. -->
		                                {platformTargetProperty}    <Nullable>enable</Nullable>
		                                {options.ExtraProperties}  </PropertyGroup>
		                                  <ItemGroup>
		                                    <PackageReference Include="{UmbrellaPackage.Id}" Version="{cheatEngineSdkVersion}" />
		                                  </ItemGroup>
		                                </Project>
		                                """);

		File.WriteAllText(Path.Combine(directory, "Plugin.cs"), PluginSource);
		if (options.IncludeLuaFunction)
		{
			File.WriteAllText(Path.Combine(directory, "Functions.cs"), LuaFunctionSource);
		}

		if (options.IncludeLegacyAobConsumer)
		{
			File.WriteAllText(Path.Combine(directory, "LegacyAobConsumer.cs"), LegacyAobSource);
		}

		if (options.IncludeTargetBoundAllocationConsumer)
		{
			File.WriteAllText(Path.Combine(directory, "TargetBoundAllocationBackend.cs"), TargetBoundAllocationSource);
		}

		if (options.IncludeRecordAndSymbolContract)
		{
			File.WriteAllText(Path.Combine(directory, "RecordAndSymbolContractConsumer.cs"),
				RecordAndSymbolContractSource);
		}

		if (options.IncludeValueScanConsumer)
		{
			File.WriteAllText(Path.Combine(directory, "ValueScanConsumer.cs"), ValueScanSource);
		}

		WriteNuGetConfig(directory, localFeedDirectory, UmbrellaPackage.Id);

		string assemblyPath = Path.Combine(directory, "bin", "Release", "net10.0", $"{name}.dll");
		return new ThrowawayConsumer(directory, projectPath, assemblyPath);
	}

	/// <summary>
	///     Scaffolds a package-only executable that runs generated Lua bindings against exactly one fixture-supplied
	///     Lua 5.3 DLL. <paramref name="extraProperties" /> is required so the fixture, rather than this scaffold,
	///     explicitly opts into the unsafe compilation generated <c>[LuaFunction]</c> thunks require.
	/// </summary>
	public static ThrowawayConsumer CreateRuntimeExecutable(string parentDirectory, string name,
		string cheatEngineSdkVersion, string localFeedDirectory, string extraProperties, string targetFramework = "net10.0")
	{
		return CreateExecutable(parentDirectory, name, cheatEngineSdkVersion, localFeedDirectory, extraProperties,
			"Program.cs", RuntimeProgramSource, targetFramework);
	}

	/// <summary>
	///     Scaffolds the intentional CESDK2005 consumer: two otherwise valid generated Lua functions share one Lua
	///     global name. <paramref name="extraProperties" /> must explicitly enable unsafe code so CESDK2001 does not
	///     mask that duplicate-name diagnostic.
	/// </summary>
	public static ThrowawayConsumer CreateInvalidDuplicateLuaFunctionConsumer(string parentDirectory, string name,
		string cheatEngineSdkVersion, string localFeedDirectory, string extraProperties)
	{
		return CreateExecutable(parentDirectory, name, cheatEngineSdkVersion, localFeedDirectory, extraProperties,
			"Program.cs", DuplicateLuaFunctionProgramSource);
	}

	/// <summary>
	///     Scaffolds a package-only executable whose source executes a generated Lua binding against the fixture-supplied
	///     native Lua module. It never activates a Cheat Engine host; the fixture supplies trim/AOT/RID properties.
	/// </summary>
	public static ThrowawayConsumer CreateAotExecutable(string parentDirectory, string name,
		string cheatEngineSdkVersion,
		string localFeedDirectory, string extraProperties)
	{
		return CreateExecutable(parentDirectory, name, cheatEngineSdkVersion, localFeedDirectory, extraProperties,
			"Program.cs", AotProgramSource);
	}

	/// <summary>
	///     Scaffolds a valid plugin that reaches the umbrella package only through a packed relay package. The source
	///     intentionally remains the same as a direct consumer: package compile references must still flow, while the
	///     package's direct-only build assets must not.
	/// </summary>
	public static ThrowawayConsumer CreateIndirect(string parentDirectory, string carrierPackageId,
		string carrierPackageVersion, string localFeedDirectory)
	{
		const string consumerName = "IndirectConsumer";
		string directory = Path.Combine(parentDirectory, consumerName);
		System.IO.Directory.CreateDirectory(directory);

		string projectPath = Path.Combine(directory, $"{consumerName}.csproj");
		File.WriteAllText(projectPath, $"""
		                                <Project Sdk="Microsoft.NET.Sdk">
		                                  <PropertyGroup>
		                                    <TargetFramework>net10.0</TargetFramework>
		                                    <PlatformTarget>x64</PlatformTarget>
		                                    <Nullable>enable</Nullable>
		                                  </PropertyGroup>
		                                  <ItemGroup>
		                                    <PackageReference Include="{carrierPackageId}" Version="{carrierPackageVersion}" />
		                                  </ItemGroup>
		                                </Project>
		                                """);
		File.WriteAllText(Path.Combine(directory, "Plugin.cs"), PluginSource);
		WriteNuGetConfig(directory, localFeedDirectory, carrierPackageId, UmbrellaPackage.Id);

		string assemblyPath = Path.Combine(directory, "bin", "Release", "net10.0", $"{consumerName}.dll");
		return new ThrowawayConsumer(directory, projectPath, assemblyPath);
	}

	private static ThrowawayConsumer CreateExecutable(string parentDirectory, string name, string cheatEngineSdkVersion,
		string localFeedDirectory, string extraProperties, string sourceFileName, string source, string targetFramework = "net10.0")
	{
		string directory = Path.Combine(parentDirectory, name);
		System.IO.Directory.CreateDirectory(directory);

		string projectPath = Path.Combine(directory, $"{name}.csproj");
		File.WriteAllText(projectPath, $"""
		                                <Project Sdk="Microsoft.NET.Sdk">
		                                  <PropertyGroup>
		                                    <TargetFramework>{targetFramework}</TargetFramework>
		                                    <OutputType>Exe</OutputType>
		                                    <Nullable>enable</Nullable>
		                                {extraProperties}  </PropertyGroup>
		                                  <ItemGroup>
		                                    <PackageReference Include="{UmbrellaPackage.Id}" Version="{cheatEngineSdkVersion}" />
		                                  </ItemGroup>
		                                </Project>
		                                """);
		File.WriteAllText(Path.Combine(directory, sourceFileName), source);
		WriteNuGetConfig(directory, localFeedDirectory, UmbrellaPackage.Id);

		string assemblyPath = Path.Combine(directory, "bin", "Release", targetFramework, $"{name}.dll");
		return new ThrowawayConsumer(directory, projectPath, assemblyPath);
	}

	// <clear/> isolates restore from arbitrary user/machine configuration. The exact CheatEngine.SDK mapping keeps
	// package restore on this fixture's freshly packed feed; nuget.org remains only for external SDK dependencies.
	private static void WriteNuGetConfig(string directory, string localFeedDirectory, params string[] localPackageIds)
	{
		StringBuilder packageMappings = new();
		foreach (string packageId in localPackageIds)
		{
			packageMappings.Append("          <package pattern=\"");
			packageMappings.Append(packageId);
			packageMappings.Append("\" />\n");
		}

		File.WriteAllText(Path.Combine(directory, "NuGet.Config"), $"""
		                                                            <?xml version="1.0" encoding="utf-8"?>
		                                                            <configuration>
		                                                              <packageSources>
		                                                                <clear />
		                                                                <add key="cheatengine-sdk-local" value="{localFeedDirectory}" />
		                                                                <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
		                                                              </packageSources>
		                                                              <packageSourceMapping>
		                                                                <clear />
		                                                                <packageSource key="cheatengine-sdk-local">
		                                                            {packageMappings}        </packageSource>
		                                                                <packageSource key="nuget.org">
		                                                                  <package pattern="*" />
		                                                                </packageSource>
		                                                              </packageSourceMapping>
		                                                            </configuration>
		                                                            """);
	}

	/// <summary>
	///     Restores the package identities mapped to the local feed (see <see cref="Create" />); no other consumer step
	///     restores again. Nuget.org remains available only for package identities not mapped to that feed.
	///     <paramref name="packagesDirectory" /> is passed as <c>--packages</c> so extraction lands in a directory the
	///     caller controls, never the machine-wide global-packages folder: NuGet treats a given package id+version as
	///     immutable once extracted there, so a stale extraction left by an earlier run (this fixture, a developer's own
	///     restore, or another parallel build) would otherwise be reused silently even though this run's
	///     <c>dotnet pack</c> produced different content under the same MinVer-derived version (see
	///     <c>PackagedUmbrellaFixture</c>'s own remarks).
	/// </summary>
	public Task<ProcessResult> RestoreAsync(TimeSpan timeout, string packagesDirectory)
	{
		return ProcessRunner.RunAsync(
			DotnetExecutable,
			$"restore \"{ProjectPath}\" --configfile \"{Path.Combine(Directory, "NuGet.Config")}\" --packages \"{packagesDirectory}\" --no-http-cache --force-evaluate --nologo",
			Directory,
			timeout);
	}

	/// <summary>A real Release build: what produces <see cref="AssemblyPath" /> and runs the packaged generators/analyzers.</summary>
	public Task<ProcessResult> BuildAsync(TimeSpan timeout)
	{
		return ProcessRunner.RunAsync(DotnetExecutable, $"build \"{ProjectPath}\" -c Release --no-restore --nologo", Directory,
			timeout);
	}

	/// <summary>Runs the built executable with its required one argument: the test fixture's Lua 5.3 DLL path.</summary>
	public Task<ProcessResult> RunAsync(string luaLibraryPath, TimeSpan timeout)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(luaLibraryPath);
		return ProcessRunner.RunAsync(DotnetExecutable, $"\"{AssemblyPath}\" \"{luaLibraryPath}\"", Directory, timeout);
	}

	/// <summary>Cleans the consumer output without restoring, so the following build validates normal SDK copy bookkeeping.</summary>
	public Task<ProcessResult> CleanAsync(TimeSpan timeout)
	{
		return ProcessRunner.RunAsync("dotnet", $"clean \"{ProjectPath}\" -c Release --nologo", Directory,
			timeout);
	}

	/// <summary>Publishes the consumer into <paramref name="outputDirectory" /> without restoring again.</summary>
	public Task<ProcessResult> PublishAsync(TimeSpan timeout, string outputDirectory)
	{
		return ProcessRunner.RunAsync("dotnet",
			$"publish \"{ProjectPath}\" -c Release --no-restore --nologo -o \"{outputDirectory}\"", Directory,
			timeout);
	}

	/// <summary>
	///     Runs the native executable emitted by a publish into <paramref name="outputDirectory" /> with the Lua 5.3
	///     fixture path the AOT probe requires to execute its generated binding.
	/// </summary>
	public Task<ProcessResult> RunPublishedAsync(string outputDirectory, string luaLibraryPath, TimeSpan timeout)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
		ArgumentException.ThrowIfNullOrWhiteSpace(luaLibraryPath);
		string executableName = Path.GetFileNameWithoutExtension(ProjectPath) + ".exe";
		string executablePath = Path.Combine(outputDirectory, executableName);
		return ProcessRunner.RunAsync(executablePath, $"\"{luaLibraryPath}\"", outputDirectory, timeout);
	}

	/// <summary>
	///     Evaluates (does not build: no <c>-target</c>, per the MSBuild command-line reference) the named MSBuild
	///     properties after restore, exactly as the packaged <c>build/CheatEngine.SDK.props</c> and this project's own
	///     <c>PropertyGroup</c> leave them.
	/// </summary>
	public async Task<IReadOnlyDictionary<string, string>> GetPropertiesAsync(TimeSpan timeout,
		params string[] propertyNames)
	{
		string switches = string.Join(' ', propertyNames.Select(static p => $"-getProperty:{p}"));
		ProcessResult result = await ProcessRunner.RunAsync("dotnet",
				$"build \"{ProjectPath}\" -c Release --no-restore --nologo {switches}", Directory, timeout)
			.ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw new InvalidOperationException(
				$"'dotnet build -getProperty' failed for '{ProjectPath}' (exit {result.ExitCode.ToString(CultureInfo.InvariantCulture)}):{Environment.NewLine}{result.CombinedOutput}");
		}

		Dictionary<string, string> values = new(StringComparer.Ordinal);

		// MSBuild emits a bare value for one requested property and a properties object when several are requested.
		if (propertyNames.Length == 1)
		{
			values[propertyNames[0]] = result.StandardOutput.Trim();
			return values;
		}

		int jsonStart = result.StandardOutput.AsSpan().IndexOf('{');
		if (jsonStart < 0)
		{
			throw new InvalidOperationException(
				$"'dotnet build -getProperty' for '{ProjectPath}' produced no JSON on standard output:{Environment.NewLine}{result.CombinedOutput}");
		}

		using JsonDocument document = JsonDocument.Parse(result.StandardOutput[jsonStart..]);
		JsonElement properties = document.RootElement.GetProperty("Properties");
		foreach (string name in propertyNames)
		{
			values[name] = properties.TryGetProperty(name, out JsonElement value)
				? value.GetString() ?? string.Empty
				: string.Empty;
		}

		return values;
	}

	/// <summary>Optional source and project switches used when scaffolding a packaged consumer.</summary>
	internal sealed class CreateOptions
	{
		public string ExtraProperties
		{
			get;
			init;
		} = "";

		public string? PlatformTarget
		{
			get;
			init;
		} = "x64";

		public bool IncludeLuaFunction
		{
			get;
			init;
		}

		public bool IncludeLegacyAobConsumer
		{
			get;
			init;
		}

		public bool IncludeTargetBoundAllocationConsumer
		{
			get;
			init;
		}

		public bool IncludeRecordAndSymbolContract
		{
			get;
			init;
		}

		public bool IncludeValueScanConsumer
		{
			get;
			init;
		}
	}
}
