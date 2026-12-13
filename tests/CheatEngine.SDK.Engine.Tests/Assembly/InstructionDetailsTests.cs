using CheatEngine.SDK.Engine.Assembly;
using CheatEngine.SDK.Engine.Tests.Support;
using CheatEngine.SDK.Engine.Values;
using CheatEngine.SDK.Lua.State;
using CheatEngine.SDK.Tests.Shared.NativeLua;

namespace CheatEngine.SDK.Engine.Tests.Assembly;

[Trait("Category", "NativeLua")]
public sealed class InstructionDetailsTests
{
	[Fact]
	public void Buffer_preview_uses_only_supplied_bytes_preserves_origin_and_bounds_output()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            function disassembleBytes(hex, origin)
		                              if hex == "90" then assert(origin == 0) return "nop", {bytes={144}} end
		                              if hex == "0F" then return "", {bytes={15}} end
		                              assert(hex == "90AB" and origin == -1)
		                              return "λ", {bytes={144}}
		                            end
		                            """u8);
		Assert.Equal(InstructionOperationStatus.Success,
			InstructionDetails.TryDisassembleBytes([0x90], null, 3, out string first));
		Assert.Equal("nop", first);
		Assert.Equal(InstructionOperationStatus.Success,
			InstructionDetails.TryDisassembleBytes([0x90, 0xAB], new Address(ulong.MaxValue), 2, out string text));
		Assert.Equal("λ", text);
		Assert.Equal(InstructionOperationStatus.OutputTooLong,
			InstructionDetails.TryDisassembleBytes([0x90, 0xAB], new Address(ulong.MaxValue), 1, out string rejected));
		Assert.Empty(rejected);
		Assert.Equal(InstructionOperationStatus.InvalidResult,
			InstructionDetails.TryDisassembleBytes([0x0F], null, 2, out _));
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Preview_rejects_replaced_missing_malformed_or_extended_instruction_bytes()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
		                            function disassembleBytes(hex, origin)
		                              assert(hex == "CC")
		                              if origin == 1 then return "nop", {bytes={144}} end
		                              if origin == 2 then return "int3" end
		                              if origin == 3 then return "int3", {} end
		                              if origin == 4 then return "int3", {bytes={}} end
		                              if origin == 5 then return "int3", {bytes={204, 0}} end
		                              if origin == 6 then return "int3", {bytes={204, extra=true}} end
		                              return "int3", {bytes={204}}
		                            end
		                            """u8);
		for (ulong origin = 1; origin <= 6; origin++)
		{
			Assert.Equal(InstructionOperationStatus.InvalidResult,
				InstructionDetails.TryDisassembleBytes([0xCC], new Address(origin), 64, out string rejected));
			Assert.Empty(rejected);
			Assert.Equal(0, scope.State.Top);
		}

		Assert.Equal(InstructionOperationStatus.Success,
			InstructionDetails.TryDisassembleBytes([0xCC], null, 64, out string text));
		Assert.Equal("int3", text);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void An_invalid_preview_is_rejected_before_host_access()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => InstructionDetails.TryDisassembleBytes([], null, 1, out _));
		byte[] oversized = new byte[InstructionDetails.MaximumInputBytes + 1];
		Assert.Throws<ArgumentOutOfRangeException>(() => InstructionDetails.TryDisassembleBytes(oversized, null, 1, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() =>
			InstructionDetails.TryDisassembleBytes([0x90], null, InstructionDetails.MaximumUtf8Bytes + 1, out _));
	}

	[Fact]
	public void Headers_and_ranges_distinguish_absence_and_failed_reads_and_check_the_target()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State);
		EngineTest.Run(scope.State, """
		                            function getHeader(a)
		                              if a == 1 then return nil end
		                              if a == 2 then pid = 8 end
		                              return "λ"
		                            end
		                            function getFunctionRange(a)
		                              if a == 1 then return nil, nil end
		                              if a == 2 then return 7, 4 end
		                              if a == 3 then return "7", 9 end
		                              return 4, 7
		                            end
		                            """u8);
		Assert.Equal(InstructionOperationStatus.Success, InstructionDetails.TryGetHeader(profile, 1UL, 0, out string empty));
		Assert.Empty(empty);
		Assert.Equal(InstructionOperationStatus.Success, InstructionDetails.TryGetHeader(profile, 3UL, 2, out string header));
		Assert.Equal("λ", header);
		Assert.Equal(InstructionOperationStatus.OutputTooLong, InstructionDetails.TryGetHeader(profile, 3UL, 1, out _));
		Assert.Equal(InstructionOperationStatus.Success,
			InstructionDetails.TryEstimateFunctionRange(profile, 1UL, out EstimatedFunctionRange? range));
		Assert.Null(range);
		Assert.Equal(InstructionOperationStatus.InvalidResult, InstructionDetails.TryEstimateFunctionRange(profile, 2UL, out _));
		Assert.Equal(InstructionOperationStatus.InvalidResult, InstructionDetails.TryEstimateFunctionRange(profile, 3UL, out _));
		Assert.Equal(InstructionOperationStatus.Success, InstructionDetails.TryEstimateFunctionRange(profile, 5UL, out range));
		Assert.Equal(new EstimatedFunctionRange(4UL, 7UL), range);
		Assert.Equal(InstructionOperationStatus.TargetChanged,
			InstructionDetails.TryGetHeader(profile, 2UL, 2, out string rejected));
		Assert.Empty(rejected);
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Copied_fields_survive_decoder_cleanup_and_later_decodes()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State);
		EngineTest.Run(scope.State, """
		                            released = 0
		                            function createDisassembler()
		                              local data = {prefix="", opcode="nop", parameters="", description="λ", bytes={144}}
		                              return {
		                                disassemble=function(a) data.address=a end,
		                                getLastDisassembleData=function() return data end,
		                                destroy=function() data.bytes[1]=0 data.opcode="" released=released+1 end
		                              }
		                            end
		                            """u8);
		scope.State.PushInteger(17);
		Assert.Equal(InstructionOperationStatus.Success,
			InstructionDetails.TryDecodeInstruction(profile, 42UL, 5, out DecodedInstruction first));
		Assert.Equal(InstructionOperationStatus.Success,
			InstructionDetails.TryDecodeInstruction(profile, 88UL, 5, out DecodedInstruction next));
		Assert.Equal(42UL, first.Address.Value);
		Assert.Equal(88UL, next.Address.Value);
		Assert.Equal(string.Empty, first.Prefix);
		Assert.Equal("nop", first.Opcode);
		Assert.Equal("λ", first.Description);
		Assert.Equal<byte>([144], first.Bytes);
		Assert.Equal(InstructionOperationStatus.OutputTooLong,
			InstructionDetails.TryDecodeInstruction(profile, 88UL, 4, out DecodedInstruction rejected));
		Assert.Equal(default, rejected);
		EngineTest.Run(scope.State, "assert(released == 3)"u8);
		Assert.Equal(1, scope.State.Top);
		Assert.Equal(17, EngineTest.ReadInteger(scope.State, -1));
		scope.State.Pop(1);
	}

	[Fact]
	public void Decode_distinguishes_unavailable_prefix_metadata_from_reported_prefix_text()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State);
		EngineTest.Run(scope.State, """
		                            function createDisassembler()
		                              local data = {opcode="movsb", isRep=true, bytes={243,164}}
		                              return {
		                                disassemble=function(a)
		                                  data.address=a
		                                  if a == 2 then data.prefix="repe " end
		                                end,
		                                getLastDisassembleData=function() return data end,
		                                destroy=function() end
		                              }
		                            end
		                            """u8);
		Assert.Equal(InstructionOperationStatus.Success,
			InstructionDetails.TryDecodeInstruction(profile, 1UL, 5, out DecodedInstruction omitted));
		Assert.Null(omitted.Prefix);
		Assert.Equal("movsb", omitted.Opcode);
		Assert.Equal<byte>([0xF3, 0xA4], omitted.Bytes);
		Assert.Equal(InstructionOperationStatus.Success,
			InstructionDetails.TryDecodeInstruction(profile, 2UL, 10, out DecodedInstruction reported));
		Assert.Equal("repe ", reported.Prefix);
		Assert.Equal(InstructionOperationStatus.OutputTooLong,
			InstructionDetails.TryDecodeInstruction(profile, 2UL, 9, out _));
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Protected_errors_bad_rows_and_target_changes_release_each_owned_decoder_once()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		InstructionTargetProfile profile = Observe(scope.State);
		EngineTest.Run(scope.State, """
		                            released = 0
		                            function createDisassembler()
		                              local data = {opcode="nop", bytes={144}}
		                              return {
		                                disassemble=function(a)
		                                  data.address=a
		                                  if a == 1 then error("decode") end
		                                  if a == 2 then data.bytes={-1} end
		                                  if a == 3 then data.bytes={144,extra=true} end
		                                  if a == 4 then data.address=3 end
		                                  if a == 6 then pid=8 end
		                                end,
		                                getLastDisassembleData=function() return data end,
		                                destroy=function() released=released+1 if data.address==5 then error("release") end end
		                              }
		                            end
		                            """u8);
		InstructionOperationStatus[] expected = [
			InstructionOperationStatus.LuaFailure, InstructionOperationStatus.InvalidResult,
			InstructionOperationStatus.InvalidResult, InstructionOperationStatus.InvalidResult,
			InstructionOperationStatus.LuaFailure, InstructionOperationStatus.TargetChanged
		];
		for (int index = 0; index < expected.Length; index++)
		{
			Assert.Equal(expected[index],
				InstructionDetails.TryDecodeInstruction(profile, (ulong) (index + 1), 8, out DecodedInstruction rejected));
			Assert.Equal(default, rejected);
			Assert.Equal(0, scope.State.Top);
		}

		EngineTest.Run(scope.State, "assert(released == 6)"u8);
	}

	private static InstructionTargetProfile Observe(LuaState state)
	{
		EngineTest.Run(state, """
		                      pid = 7
		                      function getOpenedProcessID() return pid end
		                      function targetIs64Bit() return true end
		                      function targetIsX86() return true end
		                      function targetIsArm() return false end
		                      """u8);
		Assert.Equal(InstructionOperationStatus.Success,
			InstructionProfiles.TryObserveCurrent(out InstructionTargetProfile profile));
		return profile;
	}
}
