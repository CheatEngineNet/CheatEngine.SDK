using System;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Annotations.Threading;
using CheatEngine.SDK.Engine.Tables;
using CheatEngine.SDK.Lua.CompilerServices;
using CheatEngine.SDK.Lua.References;
using CheatEngine.SDK.Lua.Runtime;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.Inspection;

/// <summary>Reads definitions from Cheat Engine's global structure list on the main thread.</summary>
/// <remarks>
///     Indexes are zero-based and can change between calls. A page includes its own header so callers can check
///     which definition they received. No borrowed host object escapes the call. A name is limited to 4,096 UTF-8
///     bytes and a single call copies at most 4 MiB of names. Failed reads leave the destination untouched.
/// </remarks>
public static class StructureCatalog
{
	private const int NameLimit = 4096;
	private const int TextBudget = 4 * 1024 * 1024;
	private static readonly LuaRef SCount = new();
	private static readonly LuaRef SStructure = new();

	/// <summary>Copies the global structure list in host order, including duplicate names.</summary>
	/// <param name="destination">The maximum number of headers to copy.</param>
	/// <param name="count">The global count on success or insufficient entry capacity, otherwise zero.</param>
	/// <returns>The read status. An empty list succeeds. A capacity or text limit returns <see cref="InspectionStatus.DestinationTooSmall" />.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or the caller is off the main thread.</exception>
	[MainThreadOnly]
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetStructures(Span<StructureInfo> destination, out int count)
	{
		count = 0;
		using LuaRuntimeOperation operation = Acquire();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		InspectionStatus status = ReadCount(state, out int length);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (length > destination.Length)
		{
			count = length;
			return InspectionStatus.DestinationTooSmall;
		}

		int remaining = TextBudget;
		StructureInfo[] copy = new StructureInfo[length];
		for (int i = 0; i < length; i++)
		{
			using LuaFrame item = new(state);
			status = ReadHeader(state, i, ref remaining, out copy[i]);
			if (status != InspectionStatus.Success)
			{
				return status;
			}
		}

		copy.AsSpan().CopyTo(destination);
		count = length;
		return InspectionStatus.Success;
	}

	/// <summary>Reads a page of field definitions and the owning header from the same structure.</summary>
	/// <param name="structureIndex">The zero-based position in the global list.</param>
	/// <param name="startIndex">The first field to copy. The end of the definition gives an empty page.</param>
	/// <param name="destination">The page buffer. Pass an empty span to read just the header.</param>
	/// <param name="structure">The current structure header, or default on failure.</param>
	/// <param name="count">Number of fields copied, or zero on failure.</param>
	/// <returns>The read status. A missing definition or a start past the end returns <see cref="InspectionStatus.NotFound" />.</returns>
	/// <exception cref="ArgumentOutOfRangeException">An index is negative.</exception>
	/// <exception cref="InvalidOperationException">The plugin is disabled or the caller is off the main thread.</exception>
	[MainThreadOnly]
	[RequiresPluginEnabled]
	public static InspectionStatus TryReadElements(int structureIndex, int startIndex, Span<StructureElementInfo> destination,
		out StructureInfo structure, out int count)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(structureIndex);
		ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
		structure = default;
		count = 0;
		using LuaRuntimeOperation operation = Acquire();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		InspectionStatus status = ReadCount(state, out int available);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (structureIndex >= available)
		{
			return InspectionStatus.NotFound;
		}

		int remaining = TextBudget;
		status = ReadHeader(state, structureIndex, ref remaining, out StructureInfo header);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (startIndex > header.ElementCount)
		{
			return InspectionStatus.NotFound;
		}

		int length = Math.Min(destination.Length, header.ElementCount - startIndex);
		StructureElementInfo[] copy = new StructureElementInfo[length];
		for (int i = 0; i < length; i++)
		{
			using LuaFrame item = new(state);
			status = ReadElement(state, startIndex + i, ref remaining, out copy[i]);
			if (status != InspectionStatus.Success)
			{
				return status;
			}
		}

		copy.AsSpan().CopyTo(destination);
		structure = header;
		count = length;
		return InspectionStatus.Success;
	}

	private static LuaRuntimeOperation Acquire()
	{
		if (!LuaRuntime.IsMainThread)
		{
			throw new InvalidOperationException("Structure inspection requires the main thread of an enabled plugin.");
		}

		return LuaRuntime.AcquireOperation();
	}

	private static InspectionStatus ReadCount(LuaState state, out int count)
	{
		count = 0;
		using LuaFrame frame = new(state);
		InspectionStatus status = PushFunction(state, SCount, "getStructureCount"u8);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		return state.TryCall(0, 1).IsOk ? Number(state, out count) : InspectionStatus.LuaFailure;
	}

	private static InspectionStatus PushFunction(LuaState state, LuaRef cache, ReadOnlySpan<byte> name)
	{
		return LuaGlobalFunctions.TryPushWithStatus(state, cache, name) switch
		{
			LuaGlobalPushStatus.Success => InspectionStatus.Success,
			LuaGlobalPushStatus.Unavailable => InspectionStatus.GlobalUnavailable,
			_ => InspectionStatus.LuaFailure
		};
	}

	// Leaves the definition on the stack for subsequent element reads within the caller's frame.
	private static InspectionStatus ReadHeader(LuaState state, int index, ref int remaining, out StructureInfo header)
	{
		header = default;
		InspectionStatus status = PushFunction(state, SStructure, "getStructure"u8);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		state.PushInteger(index);
		if (!state.TryCall(1, 1).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		status = Name(state, ref remaining, out string name);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		status = Field(state, "Size"u8, out int size);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		status = Field(state, "Count"u8, out int count);
		if (status == InspectionStatus.Success)
		{
			header = new StructureInfo(name, size, count);
		}

		return status;
	}

	private static InspectionStatus ReadElement(LuaState state, int index, ref int remaining, out StructureElementInfo element)
	{
		element = default;
		if (!state.TryGetField(-1, "getElement"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		state.PushInteger(index);
		if (!state.TryCall(1, 1).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		InspectionStatus status = Name(state, ref remaining, out string name);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		status = Field(state, "Offset"u8, out int offset);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		status = Field(state, "Vartype"u8, out int type);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (!state.TryGetField(-1, "getBytesize"u8).IsOk || !state.TryCall(0, 1).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		status = Number(state, out int size);
		if (status == InspectionStatus.Success)
		{
			element = new StructureElementInfo(name, offset, size, type);
		}

		return status;
	}

	private static InspectionStatus Name(LuaState state, ref int remaining, out string name)
	{
		name = string.Empty;
		if (state.IsNil(-1))
		{
			return InspectionStatus.NotFound;
		}

		if (!state.IsTable(-1) && !state.IsUserdata(-1))
		{
			return InspectionStatus.InvalidResult;
		}

		using LuaFrame frame = new(state);
		if (!state.TryGetField(-1, "Name"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		InspectionStatus status = TableText.Read(state, Math.Min(NameLimit, remaining), out name);
		if (status == InspectionStatus.Success)
		{
			remaining -= (int) state.RawLength(-1);
		}

		return status;
	}

	private static InspectionStatus Field(LuaState state, ReadOnlySpan<byte> field, out int value)
	{
		using LuaFrame frame = new(state);
		value = 0;
		return state.TryGetField(-1, field).IsOk ? Number(state, out value) : InspectionStatus.LuaFailure;
	}

	private static InspectionStatus Number(LuaState state, out int value)
	{
		value = 0;
		if (!state.IsInteger(-1) || !state.TryReadInteger(-1, out long raw) || raw is < 0 or > int.MaxValue)
		{
			return InspectionStatus.InvalidResult;
		}

		value = (int) raw;
		return InspectionStatus.Success;
	}
}
