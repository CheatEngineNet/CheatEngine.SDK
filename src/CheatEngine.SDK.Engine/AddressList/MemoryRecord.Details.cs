using System;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Engine.Enums;
using CheatEngine.SDK.Engine.Inspection;
using CheatEngine.SDK.Engine.Tables;
using CheatEngine.SDK.Lua.Marshalling;
using CheatEngine.SDK.Lua.Runtime;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.AddressList;

public readonly partial struct MemoryRecord
{
	/// <summary>Largest script copy permitted by <see cref="TryReadScript" />, in UTF-8 bytes.</summary>
	public const int MaximumScriptBytes = 1_048_576;

	/// <summary>Reads the immediate child count from CE's <c>Count</c> property.</summary>
	/// <param name="count">The nonnegative count, or zero on failure.</param>
	/// <returns>False when the property is missing, malformed or unreadable.</returns>
	[RequiresPluginEnabled]
	public bool TryGetChildCount(out int count)
	{
		if (Handle.TryGetProperty<Int32Marshaller, int>("Count"u8, out count) && count >= 0)
		{
			return true;
		}

		count = 0;
		return false;
	}

	/// <summary>Reads a script without evaluating it. Only Auto Assembler records have a script.</summary>
	/// <param name="maximumBytes">Maximum UTF-8 bytes from zero through <see cref="MaximumScriptBytes" />.</param>
	/// <param name="script">On success, null for a non-script record or the exact script text, possibly empty.</param>
	/// <returns>
	///     The read status. A missing or malformed script on an Auto Assembler record is an invalid result.
	///     A protected getter error reports <see cref="InspectionStatus.LuaFailure" />.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">The byte limit is outside the supported range.</exception>
	[RequiresPluginEnabled]
	public InspectionStatus TryReadScript(int maximumBytes, out string? script)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumBytes, MaximumScriptBytes);
		script = null;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		if (!Handle.TryGetPropertyLeavingObject(state, "Type"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		if (!EnumMarshaller<VariableType>.TryRead(state, -1, out VariableType type) || !Enum.IsDefined(type))
		{
			return InspectionStatus.InvalidResult;
		}

		if (type != VariableType.AutoAssembler)
		{
			return InspectionStatus.Success;
		}

		state.Pop(1);
		if (!state.TryGetField(-1, "Script"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		InspectionStatus status = TableText.Read(state, maximumBytes, out string text);
		if (status == InspectionStatus.Success)
		{
			script = text;
		}

		return status;
	}

	/// <summary>Reads both the numeric pointer offset and its expression. Text is limited to 4,096 UTF-8 bytes.</summary>
	/// <param name="index">The zero-based index in CE's offset array.</param>
	/// <param name="offset">The copied pair, or default on failure.</param>
	/// <returns>The read status, including <see cref="InspectionStatus.NotFound" /> for an index outside the array.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The index is negative.</exception>
	[RequiresPluginEnabled]
	public InspectionStatus TryReadOffset(int index, out MemoryRecordOffset offset)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		offset = default;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		if (!Handle.TryGetPropertyLeavingObject(state, "OffsetCount"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		if (!Int32Marshaller.TryRead(state, -1, out int count) || count < 0)
		{
			return InspectionStatus.InvalidResult;
		}

		if (index >= count)
		{
			return InspectionStatus.NotFound;
		}

		state.Pop(1);
		if (!state.TryGetField(-1, "Offset"u8).IsOk || !state.TryGetIndex(-1, index).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		if (!Int64Marshaller.TryRead(state, -1, out long value))
		{
			return InspectionStatus.InvalidResult;
		}

		state.Pop(2);
		if (!state.TryGetField(-1, "OffsetText"u8).IsOk || !state.TryGetIndex(-1, index).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		InspectionStatus status = TableText.Read(state, 4096, out string text);
		if (status == InspectionStatus.Success)
		{
			offset = new MemoryRecordOffset(value, text);
		}

		return status;
	}

	/// <summary>Determines whether an entry is a regular record, plain group header or address group.</summary>
	/// <param name="kind">The structural kind, or default on failure.</param>
	/// <returns>True when both group flags were available.</returns>
	[RequiresPluginEnabled]
	public bool TryGetGroupKind(out MemoryRecordGrouping kind)
	{
		kind = default;
		if (!Handle.TryGetProperty<BooleanMarshaller, bool>("IsGroupHeader"u8, out bool group) ||
			!Handle.TryGetProperty<BooleanMarshaller, bool>("IsAddressGroupHeader"u8, out bool addressGroup))
		{
			return false;
		}

		kind = (addressGroup, group) switch
		{
			(true, _) => MemoryRecordGrouping.AddressGroup,
			(false, true) => MemoryRecordGrouping.Group,
			_ => MemoryRecordGrouping.Record
		};
		return true;
	}

	/// <summary>Reads CE's cached readability and active processing time without fetching the record value.</summary>
	/// <param name="recordStatus">A point-in-time observation, or default on failure.</param>
	/// <returns>The read status. An absent readability flag is unknown.</returns>
	[RequiresPluginEnabled]
	public InspectionStatus TryReadDiagnostics(out MemoryRecordDiagnostics recordStatus)
	{
		recordStatus = default;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		if (!Handle.TryGetPropertyLeavingObject(state, "IsReadable"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		bool? readability = null;
		if (!state.IsNil(-1))
		{
			if (!BooleanMarshaller.TryRead(state, -1, out bool readable))
			{
				return InspectionStatus.InvalidResult;
			}

			readability = readable;
		}

		state.Pop(1);
		if (!state.TryGetField(-1, "AsyncProcessing"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		if (!BooleanMarshaller.TryRead(state, -1, out bool processing))
		{
			return InspectionStatus.InvalidResult;
		}

		long? elapsed = null;
		if (processing)
		{
			state.Pop(1);
			if (!state.TryGetField(-1, "AsyncProcessingTime"u8).IsOk)
			{
				return InspectionStatus.LuaFailure;
			}

			if (!Int64Marshaller.TryRead(state, -1, out long milliseconds) || milliseconds < 0)
			{
				return InspectionStatus.InvalidResult;
			}

			elapsed = milliseconds;
		}

		recordStatus = new MemoryRecordDiagnostics(readability, elapsed);
		return InspectionStatus.Success;
	}
}
