using CheatEngine.SDK.Engine.AddressList;
using CheatEngine.SDK.Engine.Events;
using CheatEngine.SDK.Engine.Tests.Support;
using CheatEngine.SDK.Tests.Shared.NativeLua;

namespace CheatEngine.SDK.Engine.Tests.Events;

/// <summary>Exercises the real Lua callback bridge with disposable CE object doubles.</summary>
[Trait("Category", "NativeLua")]
public sealed class HostSubscriptionTests
{
	[Fact]
	public void Timer_arms_after_handler_installation_and_destroys_once_even_after_callback_failure()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
			destroyed = 0
			function createTimer(owner, enabled)
			  assert(owner == nil and enabled == false)
			  timer = {destroy=function() destroyed=destroyed+1 end}
			  return timer
			end
			"""u8);
		int called = 0;
		Assert.True(HostSubscription.TryStartTimer(25, () =>
		{
			if (++called == 1)
			{
				throw new InvalidOperationException("fixture");
			}
		}, out HostSubscription? timer));
		EngineTest.Run(scope.State, "assert(timer.Enabled and timer.Interval==25) timer.OnTimer(timer) timer.OnTimer(timer)"u8);
		Assert.Equal(2, called);
		Assert.IsType<InvalidOperationException>(timer.LastCallbackException);
		timer.Dispose();
		timer.Dispose();
		Assert.True(timer.IsDisposed);
		Assert.Null(timer.LastCleanupException);
		EngineTest.Run(scope.State, "assert(destroyed==1)"u8);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Failed_timer_setup_rolls_back_the_created_object()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
			function createTimer()
			  return setmetatable({destroy=function() removed=true end},{__newindex=function() error('refused') end})
			end
			"""u8);
		Assert.False(HostSubscription.TryStartTimer(1, static () => { }, out HostSubscription? result));
		Assert.Null(result);
		EngineTest.Run(scope.State, "assert(removed)"u8);
	}

	[Fact]
	public void Shortcut_copies_distinct_keys_and_stops_on_disposal()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
			function createHotkey(callback, keys)
			  assert(#keys==2 and keys[1]==17 and keys[2]==135)
			  fire=callback
			  return {destroy=function() fire=nil end}
			end
			"""u8);
		int calls = 0;
		Assert.True(HostSubscription.TryRegisterHotkey([17, 135], () => calls++, out HostSubscription? key));
		EngineTest.Run(scope.State, "fire()"u8);
		Assert.Equal(1, calls);
		key.Dispose();
		EngineTest.Run(scope.State, "assert(fire==nil)"u8);
		Assert.Throws<ArgumentException>(() => HostSubscription.TryRegisterHotkey([17, 17], () => calls++, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => HostSubscription.TryRegisterHotkey([], () => calls++, out _));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Record_notification_refuses_occupied_slot_and_preserves_a_replacement(bool userOnly)
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
			record = {}
			function getAddressList() return {getMemoryRecordByID=function(id) assert(id==3) return record end} end
			"""u8);
		int calls = 0;
		MemoryRecordId id = new(3);
		Assert.True(HostSubscription.TryWatchRecord(id, userOnly, () => calls++, out HostSubscription? first));
		Assert.False(HostSubscription.TryWatchRecord(id, userOnly, () => calls++, out _));
		EngineTest.Run(scope.State, userOnly ? "record.OnValueChangedByUser()"u8 : "record.OnValueChanged()"u8);
		Assert.Equal(1, calls);
		first.Dispose();
		EngineTest.Run(scope.State, "assert(next(record)==nil)"u8);
		Assert.True(HostSubscription.TryWatchRecord(id, userOnly, () => calls++, out HostSubscription? second));
		EngineTest.Run(scope.State, """
			function other() end
			record.OnValueChanged=other
			record.OnValueChangedByUser=other
			"""u8);
		second.Dispose();
		EngineTest.Run(scope.State, "assert(record.OnValueChanged==other and record.OnValueChangedByUser==other)"u8);
	}
}
