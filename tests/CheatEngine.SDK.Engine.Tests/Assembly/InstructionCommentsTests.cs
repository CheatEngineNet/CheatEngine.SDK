using System.Text;

using CheatEngine.SDK.Engine.Assembly;
using CheatEngine.SDK.Engine.Tests.Support;
using CheatEngine.SDK.Engine.Values;
using CheatEngine.SDK.Lua.State;
using CheatEngine.SDK.Tests.Shared.NativeLua;

namespace CheatEngine.SDK.Engine.Tests.Assembly;

/// <summary>Exercises the disassembler's comment API against passive CE-shaped Lua fixtures.</summary>
[Trait("Category", "NativeLua")]
public sealed class InstructionCommentsTests
{
	[Fact]
	public void Comments_round_trip_unicode_and_clear_without_disturbing_the_stack()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State);
		EngineTest.Run(scope.State, """
		                            local annotations = {}
		                            function setComment(address, text)
		                              assert(math.type(address) == 'integer' and address == -1)
		                              annotations[address] = text
		                            end
		                            function getComment(address) return annotations[address] end
		                            """u8);
		scope.State.PushInteger(17);
		Address address = new(ulong.MaxValue);
		const string Text = "räksmörgås %s '🤖' \"literal\"";
		int size = Encoding.UTF8.GetByteCount(Text);

		Assert.Equal(InstructionOperationStatus.Success,
			InstructionComments.TryGet(profile, address, 0, out string initial, out int empty));
		Assert.Empty(initial);
		Assert.Equal(0, empty);
		Assert.Equal(InstructionOperationStatus.Success, InstructionComments.TrySet(profile, address, Text, out bool set));
		Assert.True(set);
		Assert.Equal(InstructionOperationStatus.OutputTooLong,
			InstructionComments.TryGet(profile, address, size - 1, out string rejected, out int required));
		Assert.Empty(rejected);
		Assert.Equal(size, required);
		Assert.Equal(InstructionOperationStatus.Success,
			InstructionComments.TryGet(profile, address, size, out string copied, out int bytes));
		Assert.Equal(Text, copied);
		Assert.Equal(size, bytes);
		Assert.Equal(InstructionOperationStatus.Success, InstructionComments.TryClear(profile, address, out bool cleared));
		Assert.True(cleared);
		Assert.Equal(InstructionOperationStatus.Success,
			InstructionComments.TryGet(profile, address, 0, out string removed, out int removedBytes));
		Assert.Empty(removed);
		Assert.Equal(0, removedBytes);
		Assert.Equal(1, scope.State.Top);
		Assert.Equal(17, EngineTest.ReadInteger(scope.State, -1));
		scope.State.Pop(1);
	}

	[Fact]
	public void Comments_validate_arguments_and_target_before_host_admission()
	{
		Assert.Throws<ArgumentNullException>(() => InstructionComments.TrySet(default, default, null!, out _));
		Assert.Throws<ArgumentException>(() => InstructionComments.TrySet(default, default, "a\0b", out _));
		Assert.ThrowsAny<ArgumentException>(() => InstructionComments.TrySet(default, default, "\ud800", out _));
		Assert.Throws<ArgumentException>(() => InstructionComments.TrySet(default, default,
			new string('é', (InstructionComments.MaximumUtf8Bytes / 2) + 1), out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => InstructionComments.TryGet(default, default, -1, out _, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => InstructionComments.TryGet(default, default,
			InstructionComments.MaximumUtf8Bytes + 1, out _, out _));

		Assert.Equal(InstructionOperationStatus.TargetNotSelected,
			InstructionComments.TrySet(default, default, new string('é', InstructionComments.MaximumUtf8Bytes / 2),
				out bool attempted));
		Assert.False(attempted);
		Assert.Equal(InstructionOperationStatus.TargetNotSelected,
			InstructionComments.TryGet(default, default, 0, out string result, out int count));
		Assert.Empty(result);
		Assert.Equal(0, count);
	}

	[Fact]
	public void Comments_refuse_a_different_selection_or_overwide_address_before_calling_the_setter()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State, false);
		EngineTest.Run(scope.State, """
		                            function setComment() error("unexpected edit") end
		                            function getComment() error("unexpected read") end
		                            """u8);
		Address outside = new(1UL << 32);

		Assert.Equal(InstructionOperationStatus.AddressExceedsProfileWidth,
			InstructionComments.TryClear(profile, outside, out bool overwide));
		Assert.False(overwide);
		Assert.Equal(InstructionOperationStatus.AddressExceedsProfileWidth,
			InstructionComments.TryGet(profile, outside, 10, out _, out _));
		EngineTest.Run(scope.State, "pid = 8"u8);
		Assert.Equal(InstructionOperationStatus.TargetChanged,
			InstructionComments.TryGet(profile, 1UL, 10, out _, out _));
		Assert.Equal(InstructionOperationStatus.TargetChanged,
			InstructionComments.TrySet(profile, 1UL, "note", out bool attempted));
		Assert.False(attempted);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void A_switch_during_a_call_suppresses_the_read_and_marks_the_write_uncertain()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State);
		EngineTest.Run(scope.State, """
		                            function getComment() pid = 8 return "stale" end
		                            function setComment() pid = 8 end
		                            """u8);

		Assert.Equal(InstructionOperationStatus.TargetChanged,
			InstructionComments.TryGet(profile, 1UL, 10, out string text, out int bytes));
		Assert.Empty(text);
		Assert.Equal(0, bytes);
		EngineTest.Run(scope.State, "pid = 7"u8);
		Assert.Equal(InstructionOperationStatus.TargetChanged,
			InstructionComments.TrySet(profile, 1UL, "note", out bool attempted));
		Assert.True(attempted);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Missing_globals_and_protected_failures_do_not_masquerade_as_empty_comments()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State);

		Assert.Equal(InstructionOperationStatus.GlobalUnavailable,
			InstructionComments.TryGet(profile, 1UL, 64, out _, out _));
		Assert.Equal(InstructionOperationStatus.GlobalUnavailable,
			InstructionComments.TryClear(profile, 1UL, out bool unavailable));
		Assert.False(unavailable);
		EngineTest.Run(scope.State, """
		                            function getComment() error("read failed") end
		                            function setComment() error("edit failed") end
		                            """u8);
		Assert.Equal(InstructionOperationStatus.LuaFailure,
			InstructionComments.TryGet(profile, 1UL, 64, out _, out _));
		Assert.Equal(InstructionOperationStatus.LuaFailure,
			InstructionComments.TryClear(profile, 1UL, out bool attempted));
		Assert.True(attempted);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Invalid_strings_and_coercible_numbers_never_become_comment_text()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State);
		EngineTest.Run(scope.State, """
		                            local values = {string.char(255), "a\0b", 0}
		                            function getComment(address) return values[address] end
		                            """u8);

		for (ulong address = 1; address <= 3; address++)
		{
			Assert.Equal(InstructionOperationStatus.InvalidResult,
				InstructionComments.TryGet(profile, address, 64, out string text, out int bytes));
			Assert.Empty(text);
			Assert.Equal(0, bytes);
			Assert.Equal(0, scope.State.Top);
		}
	}

	[Fact]
	public void A_global_lookup_that_selects_another_target_cannot_edit_its_comments()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State);
		EngineTest.Run(scope.State, """
		                            setmetatable(_G, {__index = function(_, key)
		                              if key == 'setComment' then
		                                pid = 8
		                                return function() error("unexpected edit") end
		                              end
		                            end})
		                            """u8);

		Assert.Equal(InstructionOperationStatus.TargetChanged,
			InstructionComments.TrySet(profile, 1UL, "note", out bool attempted));
		Assert.False(attempted);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Missing_getter_result_and_unexpected_setter_result_are_invalid()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State);
		EngineTest.Run(scope.State, """
		                            function getComment() end
		                            function setComment() return false end
		                            """u8);

		Assert.Equal(InstructionOperationStatus.InvalidResult,
			InstructionComments.TryGet(profile, 1UL, 64, out _, out _));
		Assert.Equal(InstructionOperationStatus.InvalidResult,
			InstructionComments.TryClear(profile, 1UL, out bool attempted));
		Assert.True(attempted);
		Assert.Equal(0, scope.State.Top);
	}

	private static InstructionTargetProfile Observe(LuaState state, bool wide = true)
	{
		EngineTest.Run(state, """
		                      pid = 7
		                      function getOpenedProcessID() return pid end
		                      function targetIs64Bit() return true end
		                      function targetIsX86() return true end
		                      function targetIsArm() return false end
		                      """u8);
		if (!wide)
		{
			EngineTest.Run(state, "function targetIs64Bit() return false end"u8);
		}

		Assert.Equal(InstructionOperationStatus.Success,
			InstructionProfiles.TryObserveCurrent(out InstructionTargetProfile profile));
		return profile;
	}
}
