using CheatEngine.SDK.Engine.Inspection;
using CheatEngine.SDK.Engine.Tests.Support;
using CheatEngine.SDK.Engine.Values;
using CheatEngine.SDK.Tests.Shared.NativeLua;

namespace CheatEngine.SDK.Engine.Tests.Inspection;

[Trait("Category", "NativeLua")]
public sealed class InspectionDetailsTests
{
	[Fact]
	public void Registry_reads_preserve_host_order_address_bits_and_optional_metadata()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            function symbolsDoneLoading() return false end
		                            function enumRegisteredSymbols()
		                              return {{symbolname="λ",address=-1,allocsize=0,processid=42,donotsave=false},
		                                      {symbolname="zero",address=0}}
		                            end
		                            function getModulePreference() return {[2]="z",[1]="a"} end
		                            function enumRegisteredSymbolLists()
		                              return {setmetatable({}, {__index = {Name="list",PID=42}}),{Name=""}}
		                            end
		                            """u8);
		scope.State.PushInteger(17);
		Assert.Equal(InspectionStatus.Success, InspectionDetails.TryGetSymbolsLoaded(out bool loaded));
		Assert.False(loaded);
		RegisteredSymbolInfo[] symbols = new RegisteredSymbolInfo[2];
		Assert.Equal(InspectionStatus.Success, InspectionDetails.TryGetRegisteredSymbols(symbols, out int count));
		Assert.Equal(2, count);
		Assert.Equal(new RegisteredSymbolInfo("λ", ulong.MaxValue, new MemorySize(0), 42, false), symbols[0]);
		Assert.Equal(new RegisteredSymbolInfo("zero", 0UL, null, null, null), symbols[1]);

		string[] modules = ["old", "old", "unchanged"];
		Assert.Equal(InspectionStatus.Success, InspectionDetails.TryGetModulePreferences(modules, out count));
		Assert.Equal(2, count);
		Assert.Equal<string>(["a", "z", "unchanged"], modules);
		RegisteredSymbolListInfo[] lists = new RegisteredSymbolListInfo[2];
		Assert.Equal(InspectionStatus.Success, InspectionDetails.TryGetRegisteredSymbolLists(lists, out count));
		Assert.Equal(2, count);
		Assert.Equal(new RegisteredSymbolListInfo("list", 42), lists[0]);
		Assert.Equal(new RegisteredSymbolListInfo("", null), lists[1]);
		Assert.Equal(1, scope.State.Top);
		Assert.Equal(17, EngineTest.ReadInteger(scope.State, -1));
		scope.State.Pop(1);
	}

	[Fact]
	public void Over_limit_sparse_malformed_and_protected_failures_do_not_publish_partial_results()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            local index = 0
		                            local rows = {{"x","y","z"},{[8]="x"},{"x",1},{1},{},{"x",string.rep("a",4194304)}}
		                            function getModulePreference()
		                              index = index + 1
		                              return rows[index]
		                            end
		                            function enumRegisteredSymbolLists()
		                              return {{PID=23},setmetatable({}, {__index=function() error("getter") end})}
		                            end
		                            """u8);
		string[] modules = ["old", "old"];
		foreach (InspectionStatus expected in (InspectionStatus[]) [InspectionStatus.DestinationTooSmall,
					 InspectionStatus.InvalidResult, InspectionStatus.InvalidResult, InspectionStatus.InvalidResult,
					 InspectionStatus.Success, InspectionStatus.DestinationTooSmall])
		{
			Assert.Equal(expected, InspectionDetails.TryGetModulePreferences(modules, out int written));
			Assert.Equal(0, written);
			Assert.Equal<string>(["old", "old"], modules);
			Assert.Equal(0, scope.State.Top);
		}

		RegisteredSymbolListInfo[] lists = [new("keep", 1), new("keep", 2)];
		Assert.Equal(InspectionStatus.LuaFailure, InspectionDetails.TryGetRegisteredSymbolLists(lists, out int count));
		Assert.Equal(0, count);
		Assert.Equal(new RegisteredSymbolListInfo("keep", 1), lists[0]);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Malformed_symbols_are_rejected_without_using_a_metatable_for_missing_fields()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            local index = 0
		                            local rows = {{symbolname="x",address="1"}, {symbolname="x",address=1,allocsize=-1},
		                                          {symbolname="x",address=1,donotsave=0}, {symbolname="",address=0},
		                                          {symbolname="x",address=1,processid=4294967296},
		                                          setmetatable({},{__index = function() error("unexpected") end})}
		                            function enumRegisteredSymbols()
		                              index = index + 1
		                              return {{symbolname="ok",address=0},rows[index]}
		                            end
		                            """u8);
		RegisteredSymbolInfo[] symbols = new RegisteredSymbolInfo[2];
		for (int index = 0; index < 6; index++)
		{
			Assert.Equal(InspectionStatus.InvalidResult, InspectionDetails.TryGetRegisteredSymbols(symbols, out int count));
			Assert.Equal(0, count);
			Assert.Equal(default, symbols[0]);
			Assert.Equal(0, scope.State.Top);
		}
	}

	[Fact]
	public void Both_membership_queries_receive_the_address_and_a_failed_second_query_discards_the_first()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            function inModule(address) assert(address == -1) return true end
		                            function inSystemModule(address) assert(address == -1) return system end
		                            system = false
		                            """u8);
		Address address = new(ulong.MaxValue);
		Assert.Equal(InspectionStatus.Success, InspectionDetails.TryGetModuleMembership(address, out ModuleMembership result));
		Assert.Equal(new ModuleMembership(true, false), result);
		EngineTest.Run(scope.State, "system=0"u8);
		Assert.Equal(InspectionStatus.InvalidResult, InspectionDetails.TryGetModuleMembership(address, out result));
		Assert.Equal(default, result);
		Assert.Equal(InspectionStatus.GlobalUnavailable, InspectionDetails.TryGetSymbolsLoaded(out bool loaded));
		Assert.False(loaded);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Idle_debugger_never_reads_thread_flags_and_unfamiliar_interface_codes_survive()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            active = false
		                            function isPaused() return true end
		                            function debug_isDebugging() return active end
		                            function debug_getCurrentDebuggerInterface() assert(active) return code end
		                            function debug_canBreak() assert(active) return true end
		                            function debug_isBroken() assert(active) return false end
		                            function debug_isStepping() assert(active and not fail) return true end
		                            """u8);
		Assert.Equal(InspectionStatus.Success, InspectionDetails.TryGetDebuggerObservation(out DebuggerObservation result));
		Assert.Equal(new DebuggerObservation(true, false, null, null, null, null), result);
		EngineTest.Run(scope.State, "active = true code = 93"u8);
		Assert.Equal(InspectionStatus.Success, InspectionDetails.TryGetDebuggerObservation(out result));
		Assert.Equal(new DebuggerObservation(true, true, 93, true, false, true), result);
		EngineTest.Run(scope.State, "code = nil"u8);
		Assert.Equal(InspectionStatus.Success, InspectionDetails.TryGetDebuggerObservation(out result));
		Assert.Null(result.InterfaceCode);
		EngineTest.Run(scope.State, "fail = true"u8);
		Assert.Equal(InspectionStatus.LuaFailure, InspectionDetails.TryGetDebuggerObservation(out result));
		Assert.Equal(default, result);
		Assert.Equal(0, scope.State.Top);
	}
}
