using System;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Engine.Values;
using CheatEngine.SDK.Lua.CompilerServices;
using CheatEngine.SDK.Lua.References;
using CheatEngine.SDK.Lua.Runtime;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.Inspection;

/// <summary>Reads CE's symbol registry, lookup order, module classification and debugger state on demand.</summary>
/// <remarks>
///     Each call needs an enabled plugin and a Lua state on the calling thread. These are transient host observations.
///     Collections preserve one-based Lua order in zero-based managed storage. On failure no entries are published.
///     Copied names are limited to 4 MiB of UTF-8 per call across all entries. A larger payload returns
///     <see cref="InspectionStatus.DestinationTooSmall" />.
/// </remarks>
public static class InspectionDetails
{
	private const int NameByteLimit = 4 * 1024 * 1024;
	private static readonly LuaRef SSymbolsLoaded = new();
	private static readonly LuaRef SRegisteredSymbols = new();
	private static readonly LuaRef SRegisteredLists = new();
	private static readonly LuaRef SPreferences = new();
	private static readonly LuaRef SInModule = new();
	private static readonly LuaRef SInSystemModule = new();
	private static readonly LuaRef SPaused = new();
	private static readonly LuaRef SDebugging = new();
	private static readonly LuaRef SInterface = new();
	private static readonly LuaRef SCanBreak = new();
	private static readonly LuaRef SBroken = new();
	private static readonly LuaRef SStepping = new();

	private delegate InspectionStatus ItemReader<T>(LuaState state, ref int remainingBytes, out T item);

	/// <summary>Queries the symbol handler without waiting for it or any independent provider to finish.</summary>
	/// <param name="loaded">The value of <c>symbolsDoneLoading</c> on success, otherwise false.</param>
	/// <returns>The query status. A failed query does not establish readiness.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetSymbolsLoaded(out bool loaded)
	{
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		return ReadFlag(operation.State, SSymbolsLoaded, "symbolsDoneLoading"u8, out loaded);
	}

	/// <summary>Reads user-registered names and addresses from <c>enumRegisteredSymbols</c>.</summary>
	/// <param name="destination">The caller's copy limit and output buffer.</param>
	/// <param name="count">Number of entries copied, or zero on failure.</param>
	/// <returns>The inspection status. An empty registry succeeds.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetRegisteredSymbols(Span<RegisteredSymbolInfo> destination, out int count)
	{
		return Copy(SRegisteredSymbols, "enumRegisteredSymbols"u8, ReadSymbol, destination, out count);
	}

	/// <summary>Reads registered symbol list metadata without copying their contents or acquiring their handles.</summary>
	/// <param name="destination">The caller's copy limit and output buffer.</param>
	/// <param name="count">Number of lists copied, or zero on failure.</param>
	/// <returns>The inspection status. An empty registry succeeds.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetRegisteredSymbolLists(Span<RegisteredSymbolListInfo> destination, out int count)
	{
		return Copy(SRegisteredLists, "enumRegisteredSymbolLists"u8, ReadList, destination, out count);
	}

	/// <summary>Copies the module preference order CE uses to resolve ambiguous names.</summary>
	/// <param name="destination">The caller's copy limit and output buffer.</param>
	/// <param name="count">Number of module names copied, or zero on failure.</param>
	/// <returns>The inspection status. An empty preference order succeeds.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetModulePreferences(Span<string> destination, out int count)
	{
		return Copy(SPreferences, "getModulePreference"u8, ReadName, destination, out count);
	}

	/// <summary>Asks CE whether an address lies in a module and in a system module.</summary>
	/// <param name="address">The address in the selected target.</param>
	/// <param name="membership">Both answers on success, otherwise the default value.</param>
	/// <returns>The inspection status. A successful response may contain two false answers.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetModuleMembership(Address address, out ModuleMembership membership)
	{
		membership = default;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		InspectionStatus status = ReadFlag(state, SInModule, "inModule"u8, out bool inModule, address);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		status = ReadFlag(state, SInSystemModule, "inSystemModule"u8, out bool inSystemModule, address);
		if (status == InspectionStatus.Success)
		{
			membership = new ModuleMembership(inModule, inSystemModule);
		}

		return status;
	}

	/// <summary>Reads pause state and queries active debugger details only when CE reports an active debugger.</summary>
	/// <param name="observation">The complete observation on success, otherwise the default value.</param>
	/// <returns>The inspection status. An idle debugger succeeds with null debugger-specific details.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetDebuggerObservation(out DebuggerObservation observation)
	{
		observation = default;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		InspectionStatus status = ReadFlag(state, SPaused, "isPaused"u8, out bool paused);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		status = ReadFlag(state, SDebugging, "debug_isDebugging"u8, out bool started);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (!started)
		{
			observation = new DebuggerObservation(paused, false, null, null, null, null);
			return InspectionStatus.Success;
		}

		using LuaFrame frame = new(state);
		status = Query(state, SInterface, "debug_getCurrentDebuggerInterface"u8);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (!TryReadOptionalInteger(state, out int? code))
		{
			return InspectionStatus.InvalidResult;
		}

		status = ReadFlag(state, SCanBreak, "debug_canBreak"u8, out bool canBreak);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		status = ReadFlag(state, SBroken, "debug_isBroken"u8, out bool broken);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		status = ReadFlag(state, SStepping, "debug_isStepping"u8, out bool stepping);
		if (status == InspectionStatus.Success)
		{
			observation = new DebuggerObservation(paused, true, code, canBreak, broken, stepping);
		}

		return status;
	}

	private static InspectionStatus ReadFlag(LuaState state, LuaRef cache, ReadOnlySpan<byte> name,
		out bool value, Address? address = null)
	{
		value = false;
		using LuaFrame frame = new(state);
		InspectionStatus status = Query(state, cache, name, address);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (state.TypeOf(-1) != LuaType.Boolean)
		{
			return InspectionStatus.InvalidResult;
		}

		value = state.ToBoolean(-1);
		return InspectionStatus.Success;
	}

	private static InspectionStatus Query(LuaState state, LuaRef cache, ReadOnlySpan<byte> name,
		Address? address = null)
	{
		LuaGlobalPushStatus status = LuaGlobalFunctions.TryPushWithStatus(state, cache, name);
		if (status != LuaGlobalPushStatus.Success)
		{
			return status == LuaGlobalPushStatus.Unavailable
				? InspectionStatus.GlobalUnavailable
				: InspectionStatus.LuaFailure;
		}

		if (address.HasValue)
		{
			Address.Push(state, address.Value);
		}

		int arguments = address.HasValue ? 1 : 0;
		return state.TryCall(arguments, 1).IsOk ? InspectionStatus.Success : InspectionStatus.LuaFailure;
	}

	private static InspectionStatus Copy<T>(LuaRef cache, ReadOnlySpan<byte> name, ItemReader<T> read,
		Span<T> destination, out int count)
	{
		count = 0;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		InspectionStatus status = Query(state, cache, name);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (!state.IsTable(-1) || state.RawLength(-1) > int.MaxValue)
		{
			return InspectionStatus.InvalidResult;
		}

		int length = state.RawSequenceCount(-1);
		if (length > destination.Length)
		{
			return InspectionStatus.DestinationTooSmall;
		}

		T[] snapshot = new T[length];
		status = ReadItems(state, read, snapshot);
		if (status == InspectionStatus.Success)
		{
			snapshot.AsSpan().CopyTo(destination);
			count = length;
		}

		return status;
	}

	private static InspectionStatus ReadItems<T>(LuaState state, ItemReader<T> read, T[] snapshot)
	{
		// Check actual keys as well as raw length. A sparse table can have a raw length of zero.
		int remainingBytes = NameByteLimit;
		int table = state.Top;
		int visited = 0;
		state.PushNil();
		while (true)
		{
			if (!state.TryNext(table, out bool hasNext).IsOk)
			{
				return InspectionStatus.LuaFailure;
			}

			if (!hasNext)
			{
				return visited == snapshot.Length ? InspectionStatus.Success : InspectionStatus.InvalidResult;
			}

			if (visited == snapshot.Length || !state.IsInteger(-2) || !state.TryReadInteger(-2, out long key) ||
				key < 1 || key > snapshot.Length)
			{
				return InspectionStatus.InvalidResult;
			}

			InspectionStatus status = read(state, ref remainingBytes, out snapshot[(int) key - 1]);
			if (status != InspectionStatus.Success)
			{
				return status;
			}

			visited++;
			state.Pop(1);
		}
	}

	private static InspectionStatus ReadName(LuaState state, ref int remainingBytes, out string name)
	{
		name = string.Empty;
		if (state.TypeOf(-1) != LuaType.String)
		{
			return InspectionStatus.InvalidResult;
		}

		nuint length = state.RawLength(-1);
		if (length > (nuint) remainingBytes)
		{
			return InspectionStatus.DestinationTooSmall;
		}

		if (!state.TryReadString(-1, out string? text))
		{
			return InspectionStatus.InvalidResult;
		}

		remainingBytes -= (int) length;
		name = text;
		return InspectionStatus.Success;
	}

	private static InspectionStatus ReadList(LuaState state, ref int remainingBytes, out RegisteredSymbolListInfo list)
	{
		list = default;
		if (state.TypeOf(-1) is not (LuaType.Userdata or LuaType.Table))
		{
			return InspectionStatus.InvalidResult;
		}

		// CE exposes each list as an object, so property access must protect its __index metamethod.
		using LuaFrame frame = new(state);
		if (!state.TryGetField(frame.Top, "Name"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		string? name = null;
		if (!state.IsNil(-1))
		{
			InspectionStatus status = ReadName(state, ref remainingBytes, out name);
			if (status != InspectionStatus.Success)
			{
				return status;
			}
		}

		if (!state.TryGetField(frame.Top, "PID"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		if (!TryReadOptionalInteger(state, out int? processId) || (name is null && processId is null))
		{
			return InspectionStatus.InvalidResult;
		}

		list = new RegisteredSymbolListInfo(name, processId);
		return InspectionStatus.Success;
	}

	private static InspectionStatus ReadSymbol(LuaState state, ref int remainingBytes, out RegisteredSymbolInfo symbol)
	{
		symbol = default;
		if (!state.IsTable(-1))
		{
			return InspectionStatus.InvalidResult;
		}

		using LuaFrame frame = new(state);
		if (!PushRawField(state, frame.Top, "symbolname"u8))
		{
			return InspectionStatus.LuaFailure;
		}

		InspectionStatus status = ReadName(state, ref remainingBytes, out string name);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (!PushRawField(state, frame.Top, "address"u8))
		{
			return InspectionStatus.LuaFailure;
		}

		if (name.Length == 0 || !state.IsInteger(-1) || !state.TryReadInteger(-1, out long bits))
		{
			return InspectionStatus.InvalidResult;
		}

		return ReadSymbolDetails(state, frame.Top, name, Address.FromInt64(bits), out symbol);
	}

	private static InspectionStatus ReadSymbolDetails(LuaState state, int table, string name, Address address,
		out RegisteredSymbolInfo symbol)
	{
		symbol = default;
		if (!PushRawField(state, table, "allocsize"u8))
		{
			return InspectionStatus.LuaFailure;
		}

		MemorySize? allocation = null;
		if (!state.IsNil(-1))
		{
			if (!state.IsInteger(-1) || !state.TryReadInteger(-1, out long size) || size < 0)
			{
				return InspectionStatus.InvalidResult;
			}

			allocation = new MemorySize((ulong) size);
		}

		if (!PushRawField(state, table, "processid"u8))
		{
			return InspectionStatus.LuaFailure;
		}

		if (!TryReadOptionalInteger(state, out int? processId))
		{
			return InspectionStatus.InvalidResult;
		}

		if (!PushRawField(state, table, "donotsave"u8))
		{
			return InspectionStatus.LuaFailure;
		}

		if (state.TypeOf(-1) is not (LuaType.Boolean or LuaType.Nil))
		{
			return InspectionStatus.InvalidResult;
		}

		bool? doNotSave = state.IsNil(-1) ? null : state.ToBoolean(-1);
		symbol = new RegisteredSymbolInfo(name, address, allocation, processId, doNotSave);
		return InspectionStatus.Success;
	}

	private static bool PushRawField(LuaState state, int table, ReadOnlySpan<byte> key)
	{
		if (!state.TryPushString(key).IsOk)
		{
			return false;
		}

		_ = state.RawGet(table);
		return true;
	}

	private static bool TryReadOptionalInteger(LuaState state, out int? value)
	{
		value = null;
		if (state.IsNil(-1))
		{
			return true;
		}

		if (!state.IsInteger(-1) || !state.TryReadInteger(-1, out long raw) || raw is < int.MinValue or > int.MaxValue)
		{
			return false;
		}

		value = (int) raw;
		return true;
	}
}
