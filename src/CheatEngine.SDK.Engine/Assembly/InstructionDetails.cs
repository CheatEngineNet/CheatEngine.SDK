using System;
using System.Collections.Immutable;
using System.Text;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Engine.Values;
using CheatEngine.SDK.Lua.CompilerServices;
using CheatEngine.SDK.Lua.References;
using CheatEngine.SDK.Lua.Runtime;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.Assembly;

/// <summary>Read-only instruction metadata and bounded disassembly of caller-supplied bytes.</summary>
/// <remarks>
///     Address-based reads verify the selected process before and after the operation. Byte previews instead use
///     CE's ambient decoder mode without selecting a target. All returned strings and bytes are managed copies.
/// </remarks>
public static class InstructionDetails
{
	/// <summary>Maximum number of supplied bytes accepted by one preview.</summary>
	public const int MaximumInputBytes = 65_536;

	/// <summary>Maximum total UTF-8 bytes copied by one operation.</summary>
	public const int MaximumUtf8Bytes = 1_048_576;

	private const int MaximumInstructionBytes = 32;

	private static readonly LuaRef SBytes = new();
	private static readonly LuaRef SHeader = new();
	private static readonly LuaRef SRange = new();
	private static readonly LuaRef SCreate = new();

	/// <summary>Previews the first instruction in a supplied byte sequence using CE's current decoder mode.</summary>
	/// <param name="bytes">Between one and <see cref="MaximumInputBytes" /> bytes.</param>
	/// <param name="origin">The origin for relative operands, or null to use zero.</param>
	/// <param name="maximumUtf8Bytes">Maximum copied output size, from zero to <see cref="MaximumUtf8Bytes" />.</param>
	/// <param name="text">CE's full preview on success, otherwise an empty string.</param>
	/// <returns>
	///     The query status. Missing instruction bytes or bytes that differ from the start of the supplied buffer
	///     produce <see cref="InstructionOperationStatus.InvalidResult" />. Trailing input is allowed.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">The input or text limit lies outside its bounds.</exception>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InstructionOperationStatus TryDisassembleBytes(ReadOnlySpan<byte> bytes, Address? origin,
		int maximumUtf8Bytes, out string text)
	{
		if (bytes.IsEmpty || bytes.Length > MaximumInputBytes)
		{
			throw new ArgumentOutOfRangeException(nameof(bytes), bytes.Length, "Invalid byte preview length.");
		}

		ValidateLimit(maximumUtf8Bytes);
		text = string.Empty;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		InstructionOperationStatus status = PushGlobal(state, SBytes, "disassembleBytes"u8);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		byte[] hex = new byte[bytes.Length * 2];
		if (!Convert.TryToHexString(bytes, hex, out _) || !state.TryPushString(hex).IsOk)
		{
			return InstructionOperationStatus.LuaFailure;
		}

		Address.Push(state, origin.GetValueOrDefault());
		if (!state.TryCall(2, 2).IsOk)
		{
			return InstructionOperationStatus.LuaFailure;
		}

		status = VerifyPreview(state, hex);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		state.Pop(1);
		return ReadText(state, ref maximumUtf8Bytes, false, out text);
	}

	private static InstructionOperationStatus VerifyPreview(LuaState state, ReadOnlySpan<byte> suppliedHex)
	{
		using LuaFrame frame = new(state);
		if (!state.IsTable(-1))
		{
			return InstructionOperationStatus.InvalidResult;
		}

		InstructionOperationStatus status = ReadBytes(state, state.Top, out ImmutableArray<byte> decoded);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		// CE may substitute bytes during decoding. Compare with the exact input sent to Lua before publishing text.
		Span<byte> decodedHex = stackalloc byte[MaximumInstructionBytes * 2];
		bool encoded = Convert.TryToHexString(decoded.AsSpan(), decodedHex, out int written);
		return encoded && suppliedHex.StartsWith(decodedHex[..written])
			? InstructionOperationStatus.Success
			: InstructionOperationStatus.InvalidResult;
	}

	/// <summary>Reads the user-defined address header separately from a line comment.</summary>
	/// <param name="profile">A profile observed for the selected process.</param>
	/// <param name="address">The address whose header to read.</param>
	/// <param name="maximumUtf8Bytes">Maximum copied output size, from zero to <see cref="MaximumUtf8Bytes" />.</param>
	/// <param name="header">The header, or an empty string if none exists or the operation failed.</param>
	/// <returns>The read status. Only a successful read establishes header presence.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The text limit lies outside its bounds.</exception>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InstructionOperationStatus TryGetHeader(InstructionTargetProfile profile, Address address,
		int maximumUtf8Bytes, out string header)
	{
		ValidateLimit(maximumUtf8Bytes);
		header = string.Empty;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		InstructionOperationStatus status = ReadAt(state, profile, address, SHeader, "getHeader"u8, 1);
		return status == InstructionOperationStatus.Success
			? ReadText(state, ref maximumUtf8Bytes, true, out header)
			: status;
	}

	/// <summary>Asks CE for an estimated function range around one address.</summary>
	/// <param name="profile">A profile observed for the selected process.</param>
	/// <param name="address">The address to inspect.</param>
	/// <param name="range">An estimated range, or null when CE returned no estimate or the operation failed.</param>
	/// <returns>The inspection status. Success may include a null range.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InstructionOperationStatus TryEstimateFunctionRange(InstructionTargetProfile profile, Address address,
		out EstimatedFunctionRange? range)
	{
		range = null;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		InstructionOperationStatus status = ReadAt(state, profile, address, SRange, "getFunctionRange"u8, 2);
		if (status != InstructionOperationStatus.Success || (state.IsNil(-2) && state.IsNil(-1)))
		{
			return status;
		}

		if (!state.IsInteger(-2) || !state.IsInteger(-1) || !Address.TryRead(state, -2, out Address start) ||
			!Address.TryRead(state, -1, out Address end) || start.Value > end.Value ||
			profile.Validate(start) != InstructionOperationStatus.Success ||
			profile.Validate(end) != InstructionOperationStatus.Success)
		{
			return InstructionOperationStatus.InvalidResult;
		}

		range = new EstimatedFunctionRange(start, end);
		return InstructionOperationStatus.Success;
	}

	/// <summary>Decodes one instruction in a dedicated CE disassembler and releases it before returning.</summary>
	/// <param name="profile">A profile observed for the selected process.</param>
	/// <param name="address">The instruction address.</param>
	/// <param name="maximumUtf8Bytes">Aggregate text limit, from zero to <see cref="MaximumUtf8Bytes" />.</param>
	/// <param name="instruction">
	///     Copied fields and bytes on success, otherwise the default value. The prefix is null when CE omitted
	///     the metadata field, even when the instruction has a prefix.
	/// </param>
	/// <returns>The status of the decode, cleanup and target checks. No snapshot is returned on cleanup failure.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The text limit lies outside its bounds.</exception>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InstructionOperationStatus TryDecodeInstruction(InstructionTargetProfile profile, Address address,
		int maximumUtf8Bytes, out DecodedInstruction instruction)
	{
		ValidateLimit(maximumUtf8Bytes);
		instruction = default;
		InstructionOperationStatus status = profile.Validate(address);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		status = CreateDecoder(state, profile);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		int decoder = state.Top;
		DecodedInstruction result;
		bool released;
		try
		{
			status = Decode(state, decoder, profile, address, maximumUtf8Bytes, out result);
		}
		finally
		{
			released = state.TryGetField(decoder, "destroy"u8).IsOk && state.TryCall(0, 0).IsOk;
		}

		if (!released)
		{
			return InstructionOperationStatus.LuaFailure;
		}

		if (status == InstructionOperationStatus.Success)
		{
			status = InstructionProfiles.TryVerifyCurrent(state, profile.Target);
			if (status == InstructionOperationStatus.Success)
			{
				instruction = result;
			}
		}

		return status;
	}

	private static InstructionOperationStatus CreateDecoder(LuaState state, InstructionTargetProfile profile)
	{
		InstructionOperationStatus status = InstructionProfiles.TryVerifyCurrent(state, profile.Target);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		status = PushGlobal(state, SCreate, "createDisassembler"u8);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		if (!state.TryCall(0, 1).IsOk)
		{
			return InstructionOperationStatus.LuaFailure;
		}

		return state.TypeOf(-1) is LuaType.Userdata or LuaType.Table
			? InstructionOperationStatus.Success
			: InstructionOperationStatus.InvalidResult;
	}

	private static InstructionOperationStatus Decode(LuaState state, int decoder, InstructionTargetProfile profile,
		Address address, int limit, out DecodedInstruction instruction)
	{
		instruction = default;
		using LuaFrame frame = new(state);
		InstructionOperationStatus status = InstructionProfiles.TryVerifyCurrent(state, profile.Target);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		if (!state.TryGetField(decoder, "disassemble"u8).IsOk)
		{
			return InstructionOperationStatus.LuaFailure;
		}

		Address.Push(state, address);
		if (!state.TryCall(1, 0).IsOk || !state.TryGetField(decoder, "getLastDisassembleData"u8).IsOk ||
			!state.TryCall(0, 1).IsOk)
		{
			return InstructionOperationStatus.LuaFailure;
		}

		return state.IsTable(-1)
			? ReadDecoded(state, address, limit, out instruction)
			: InstructionOperationStatus.InvalidResult;
	}

	private static InstructionOperationStatus ReadDecoded(LuaState state, Address address, int limit,
		out DecodedInstruction instruction)
	{
		instruction = default;
		int table = state.Top;
		if (!RawField(state, table, "address"u8))
		{
			return InstructionOperationStatus.LuaFailure;
		}

		if (!state.IsInteger(-1) || !Address.TryRead(state, -1, out Address observed) || observed != address)
		{
			return InstructionOperationStatus.InvalidResult;
		}

		InstructionOperationStatus status = ReadField(state, table, "prefix"u8, ref limit, true, out string prefix);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		string? reportedPrefix = state.IsNil(-1) ? null : prefix;
		status = ReadField(state, table, "opcode"u8, ref limit, false, out string opcode);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		status = ReadField(state, table, "parameters"u8, ref limit, true, out string parameters);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		status = ReadField(state, table, "description"u8, ref limit, true, out string description);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		status = ReadBytes(state, table, out ImmutableArray<byte> bytes);
		if (status == InstructionOperationStatus.Success)
		{
			instruction = new DecodedInstruction(address, reportedPrefix, opcode, parameters, description, bytes);
		}

		return status;
	}

	private static InstructionOperationStatus ReadBytes(LuaState state, int table, out ImmutableArray<byte> bytes)
	{
		bytes = [];
		if (!RawField(state, table, "bytes"u8))
		{
			return InstructionOperationStatus.LuaFailure;
		}

		if (!state.IsTable(-1) || state.RawLength(-1) is 0 or > MaximumInstructionBytes)
		{
			return InstructionOperationStatus.InvalidResult;
		}

		int byteTable = state.Top;
		int length = state.RawSequenceCount(byteTable);
		Span<byte> buffer = stackalloc byte[MaximumInstructionBytes];
		int copied = 0;
		state.PushNil();
		while (true)
		{
			if (!state.TryNext(byteTable, out bool hasNext).IsOk)
			{
				return InstructionOperationStatus.LuaFailure;
			}

			if (!hasNext)
			{
				break;
			}

			if (!state.IsInteger(-2) || !state.TryReadInteger(-2, out long key) || key < 1 || key > length ||
				!state.IsInteger(-1) || !state.TryReadInteger(-1, out long value) || value is < 0 or > byte.MaxValue)
			{
				return InstructionOperationStatus.InvalidResult;
			}

			buffer[(int) key - 1] = (byte) value;
			copied++;
			state.Pop(1);
		}

		if (copied != length)
		{
			return InstructionOperationStatus.InvalidResult;
		}

		bytes = ImmutableArray.Create<byte>(buffer[..length]);
		return InstructionOperationStatus.Success;
	}

	private static InstructionOperationStatus ReadField(LuaState state, int table, ReadOnlySpan<byte> name,
		ref int limit, bool optional, out string value)
	{
		value = string.Empty;
		return RawField(state, table, name)
			? ReadText(state, ref limit, optional, out value)
			: InstructionOperationStatus.LuaFailure;
	}

	private static bool RawField(LuaState state, int table, ReadOnlySpan<byte> name)
	{
		if (!state.TryPushString(name).IsOk)
		{
			return false;
		}

		_ = state.RawGet(table);
		return true;
	}

	private static InstructionOperationStatus ReadText(LuaState state, ref int limit, bool optional, out string value)
	{
		value = string.Empty;
		if (optional && state.IsNil(-1))
		{
			return InstructionOperationStatus.Success;
		}

		if (state.TypeOf(-1) != LuaType.String || (!optional && state.RawLength(-1) == 0))
		{
			return InstructionOperationStatus.InvalidResult;
		}

		if (state.RawLength(-1) > (nuint) limit)
		{
			return InstructionOperationStatus.OutputTooLong;
		}

		if (!state.TryReadUtf8(-1, out ReadOnlySpan<byte> text))
		{
			return InstructionOperationStatus.InvalidResult;
		}

		limit -= text.Length;
		value = Encoding.UTF8.GetString(text);
		return InstructionOperationStatus.Success;
	}

	private static InstructionOperationStatus ReadAt(LuaState state, InstructionTargetProfile profile, Address address,
		LuaRef cache, ReadOnlySpan<byte> name, int results)
	{
		InstructionOperationStatus status = profile.Validate(address);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		status = InstructionProfiles.TryVerifyCurrent(state, profile.Target);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		status = PushGlobal(state, cache, name);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		Address.Push(state, address);
		return state.TryCall(1, results).IsOk
			? InstructionProfiles.TryVerifyCurrent(state, profile.Target)
			: InstructionOperationStatus.LuaFailure;
	}

	private static InstructionOperationStatus PushGlobal(LuaState state, LuaRef cache, ReadOnlySpan<byte> name)
	{
		return LuaGlobalFunctions.TryPushWithStatus(state, cache, name) switch
		{
			LuaGlobalPushStatus.Unavailable => InstructionOperationStatus.GlobalUnavailable,
			LuaGlobalPushStatus.Success => InstructionOperationStatus.Success,
			_ => InstructionOperationStatus.LuaFailure
		};
	}

	private static void ValidateLimit(int maximumUtf8Bytes)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(maximumUtf8Bytes);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumUtf8Bytes, MaximumUtf8Bytes);
	}
}
