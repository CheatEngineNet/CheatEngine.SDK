using System;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Engine.Values;
using CheatEngine.SDK.Lua.CompilerServices;
using CheatEngine.SDK.Lua.References;
using CheatEngine.SDK.Lua.Runtime;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.Inspection;

/// <summary>Explicit, read-only observations of Cheat Engine's current debugger, speed and DBVM state.</summary>
/// <remarks>
///     Each method queries one CE global on the caller's Lua state. Nothing here starts a debugger, changes a speed
///     setting or loads a driver. Observations are independent and describe the host at the instant of the call.
///     They do not establish which process owns a breakpoint, a speed setting or a debug session.
/// </remarks>
public static class HostDiagnostics
{
	private static readonly LuaRef SDebuggerStarted = new();
	private static readonly LuaRef SDebuggerPaused = new();
	private static readonly LuaRef SBreakpoints = new();
	private static readonly LuaRef SSpeed = new();
	private static readonly LuaRef SDbvmInitialized = new();

	/// <summary>Reads whether Cheat Engine's debugger has been started.</summary>
	/// <param name="started">The value of <c>debug_isDebugging()</c> on success, otherwise false.</param>
	/// <returns>The inspection status. Only a successful read establishes the debugger state.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetDebuggerStarted(out bool started)
	{
		return ReadBoolean(SDebuggerStarted, "debug_isDebugging"u8, out started);
	}

	/// <summary>Reads whether Cheat Engine's debugger is halted on a thread.</summary>
	/// <param name="paused">The value of <c>debug_isBroken()</c> on success, otherwise false.</param>
	/// <returns>The inspection status. Only a successful read establishes the debugger state.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetDebuggerPaused(out bool paused)
	{
		return ReadBoolean(SDebuggerPaused, "debug_isBroken"u8, out paused);
	}

	/// <summary>Reads whether DBVM is loaded and working without asking Cheat Engine to initialize it.</summary>
	/// <param name="initialized">The value of <c>dbvm_initialized()</c> on success, otherwise false.</param>
	/// <returns>The inspection status. A failed query leaves this state unknown.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetDbvmInitialized(out bool initialized)
	{
		return ReadBoolean(SDbvmInitialized, "dbvm_initialized"u8, out initialized);
	}

	/// <summary>Reads Cheat Engine's last reported speed factor. A value of one does not establish activation.</summary>
	/// <param name="speed">The finite number reported by <c>speedhack_getSpeed()</c> on success, otherwise zero.</param>
	/// <returns>The inspection status. A failed query leaves this state unknown.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetSpeed(out double speed)
	{
		speed = 0;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		InspectionStatus status = Query(state, SSpeed, "speedhack_getSpeed"u8);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (state.TypeOf(-1) != LuaType.Number || !state.TryReadNumber(-1, out double value) || !double.IsFinite(value))
		{
			return InspectionStatus.InvalidResult;
		}

		speed = value;
		return InspectionStatus.Success;
	}

	/// <summary>Copies the debugger's existing breakpoint addresses in the order reported by Cheat Engine.</summary>
	/// <param name="destination">The caller's limit and output buffer. Untouched on failure.</param>
	/// <param name="count">Address count for success or insufficient capacity, otherwise zero.</param>
	/// <returns>
	///     <see cref="InspectionStatus.NotFound" /> if <c>debug_getBreakpointList()</c> returns no list, as when the
	///     debugger has not started. An empty table succeeds with zero addresses. The list may change between calls.
	/// </returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryGetBreakpoints(Span<Address> destination, out int count)
	{
		count = 0;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		InspectionStatus status = Query(state, SBreakpoints, "debug_getBreakpointList"u8);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		if (state.IsNil(-1))
		{
			return InspectionStatus.NotFound;
		}

		if (!state.IsTable(-1) || state.RawLength(-1) > int.MaxValue)
		{
			return InspectionStatus.InvalidResult;
		}

		int length = state.RawSequenceCount(-1);
		if (length > destination.Length)
		{
			count = length;
			return InspectionStatus.DestinationTooSmall;
		}

		Address[] snapshot = new Address[length];
		status = ReadAddresses(state, snapshot);
		if (status == InspectionStatus.Success)
		{
			snapshot.AsSpan().CopyTo(destination);
			count = length;
		}

		return status;
	}

	// A sparse Lua table can have a raw length of zero despite having entries. Check the actual keys and
	// restore CE's one-based order while copying. Stop at the first key outside the caller's bound.
	private static InspectionStatus ReadAddresses(LuaState state, Span<Address> addresses)
	{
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
				return visited == addresses.Length ? InspectionStatus.Success : InspectionStatus.InvalidResult;
			}

			if (visited == addresses.Length || !state.IsInteger(-2) || !state.TryReadInteger(-2, out long key) ||
				key < 1 || key > addresses.Length || !state.IsInteger(-1) || !state.TryReadInteger(-1, out long bits))
			{
				return InspectionStatus.InvalidResult;
			}

			addresses[(int) key - 1] = Address.FromInt64(bits);
			visited++;
			state.Pop(1);
		}
	}

	private static InspectionStatus ReadBoolean(LuaRef cache, ReadOnlySpan<byte> name, out bool value)
	{
		value = false;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		InspectionStatus status = Query(state, cache, name);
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

	private static InspectionStatus Query(LuaState state, LuaRef cache, ReadOnlySpan<byte> name)
	{
		return LuaGlobalFunctions.TryPushWithStatus(state, cache, name) switch
		{
			LuaGlobalPushStatus.Unavailable => InspectionStatus.GlobalUnavailable,
			LuaGlobalPushStatus.Success when state.TryCall(0, 1).IsOk => InspectionStatus.Success,
			_ => InspectionStatus.LuaFailure
		};
	}
}
