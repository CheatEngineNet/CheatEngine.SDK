using CheatEngine.SDK.Engine.Inspection;
using CheatEngine.SDK.Engine.Tests.Support;
using CheatEngine.SDK.Engine.Values;
using CheatEngine.SDK.Tests.Shared.NativeLua;

namespace CheatEngine.SDK.Engine.Tests.Inspection;

/// <summary>Exercises explicit host queries against the Lua fixture, with no installed debugger or driver.</summary>
[Trait("Category", "NativeLua")]
public sealed class HostDiagnosticsTests
{
	[Fact]
	public void Each_explicit_scalar_query_calls_only_its_reader_and_preserves_false_and_zero()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            reads = ""
		                            function debug_isDebugging() reads = reads .. "D" return true end
		                            function debug_isBroken() reads = reads .. "P" return false end
		                            function dbvm_initialized() reads = reads .. "V" return false end
		                            function speedhack_getSpeed() reads = reads .. "S" return speed end
		                            speed = 0.125
		                            """u8);
		scope.State.PushInteger(17);

		Assert.Equal(InspectionStatus.Success, HostDiagnostics.TryGetDebuggerStarted(out bool started));
		Assert.True(started);
		Assert.Equal(InspectionStatus.Success, HostDiagnostics.TryGetDebuggerPaused(out bool paused));
		Assert.False(paused);
		Assert.Equal(InspectionStatus.Success, HostDiagnostics.TryGetDbvmInitialized(out bool initialized));
		Assert.False(initialized);
		Assert.Equal(InspectionStatus.Success, HostDiagnostics.TryGetSpeed(out double initial));
		Assert.Equal(0.125, initial);
		EngineTest.Run(scope.State, "assert(reads == 'DPVS') speed = 0"u8);
		Assert.Equal(InspectionStatus.Success, HostDiagnostics.TryGetSpeed(out double zero));
		Assert.Equal(0, zero);
		Assert.Equal(1, scope.State.Top);
		Assert.Equal(17, EngineTest.ReadInteger(scope.State, -1));
		scope.State.Pop(1);
	}

	[Fact]
	public void Missing_globals_protected_errors_and_malformed_values_are_distinct()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            function debug_isBroken() error("paused") end
		                            function debug_isDebugging() return 1 end
		                            function speedhack_getSpeed() return speed end
		                            speed = "0.5"
		                            """u8);

		Assert.Equal(InspectionStatus.GlobalUnavailable, HostDiagnostics.TryGetDbvmInitialized(out bool initialized));
		Assert.False(initialized);
		Assert.Equal(InspectionStatus.LuaFailure, HostDiagnostics.TryGetDebuggerPaused(out bool paused));
		Assert.False(paused);
		Assert.Equal(InspectionStatus.InvalidResult, HostDiagnostics.TryGetDebuggerStarted(out bool started));
		Assert.False(started);
		Assert.Equal(InspectionStatus.InvalidResult, HostDiagnostics.TryGetSpeed(out double text));
		Assert.Equal(0, text);
		EngineTest.Run(scope.State, "speed = 0/0"u8);
		Assert.Equal(InspectionStatus.InvalidResult, HostDiagnostics.TryGetSpeed(out double nan));
		Assert.Equal(0, nan);
		EngineTest.Run(scope.State, "speed = math.huge"u8);
		Assert.Equal(InspectionStatus.InvalidResult, HostDiagnostics.TryGetSpeed(out double infinity));
		Assert.Equal(0, infinity);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void A_missing_list_an_idle_debugger_and_a_real_empty_list_are_distinct()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		Assert.Equal(InspectionStatus.GlobalUnavailable, HostDiagnostics.TryGetBreakpoints([], out int missing));
		Assert.Equal(0, missing);
		EngineTest.Run(scope.State, """
		                            function debug_getBreakpointList()
		                              if started then return {} end
		                            end
		                            """u8);
		Assert.Equal(InspectionStatus.NotFound, HostDiagnostics.TryGetBreakpoints([], out int idle));
		Assert.Equal(0, idle);
		EngineTest.Run(scope.State, "started = true"u8);
		Assert.Equal(InspectionStatus.Success, HostDiagnostics.TryGetBreakpoints([], out int empty));
		Assert.Equal(0, empty);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Breakpoints_return_complete_ordered_copies_only_and_preserve_full_address_bits()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            function debug_getBreakpointList()
		                              return {[3]=0x100000001, [2]=-1, [1]=0}
		                            end
		                            """u8);
		Address[] destination = [99UL, 98UL, 97UL, 96UL];
		scope.State.PushInteger(17);

		Assert.Equal(InspectionStatus.DestinationTooSmall,
			HostDiagnostics.TryGetBreakpoints(destination.AsSpan(0, 2), out int required));
		Assert.Equal(3, required);
		Assert.Equal<Address>([99UL, 98UL, 97UL, 96UL], destination);
		Assert.Equal(InspectionStatus.Success, HostDiagnostics.TryGetBreakpoints(destination, out int count));
		Assert.Equal(3, count);
		Assert.Equal<Address>([0UL, ulong.MaxValue, 0x100000001UL, 96UL], destination);
		Assert.Equal(1, scope.State.Top);
		Assert.Equal(17, EngineTest.ReadInteger(scope.State, -1));
		scope.State.Pop(1);
	}

	[Fact]
	public void Malformed_or_sparse_breakpoint_tables_never_publish_a_partial_snapshot()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            local index = 0
		                            local results = {true, {1, "2"}, {1, 2.0}, {[5]=1}, {1, named=2}}
		                            function debug_getBreakpointList()
		                              index = index + 1
		                              if index > #results then error("query failed") end
		                              return results[index]
		                            end
		                            """u8);
		Address[] destination = [7UL, 8UL];

		for (int i = 0; i < 5; i++)
		{
			Assert.Equal(InspectionStatus.InvalidResult, HostDiagnostics.TryGetBreakpoints(destination, out int count));
			Assert.Equal(0, count);
			Assert.Equal<Address>([7UL, 8UL], destination);
			Assert.Equal(0, scope.State.Top);
		}

		Assert.Equal(InspectionStatus.LuaFailure, HostDiagnostics.TryGetBreakpoints(destination, out int failed));
		Assert.Equal(0, failed);
		Assert.Equal<Address>([7UL, 8UL], destination);
		Assert.Equal(0, scope.State.Top);
	}
}
