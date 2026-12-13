using System;
using System.Diagnostics.CodeAnalysis;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Engine.Inspection;
using CheatEngine.SDK.Engine.Targets;
using CheatEngine.SDK.Engine.Values;
using CheatEngine.SDK.Lua.Runtime;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.Debugging;

/// <summary>Controls one Windows debugging session started on an already selected local development process.</summary>
/// <remarks>
///     Use on CE's main thread. The session refuses a pre-existing debugger or pause. Each command validates
///     the Lua generation, PID and creation time. CE exposes no debugger instance ID. Do not mix external
///     debugger controls with an owned session. An unobserved detach and reattach cannot be distinguished.
///     End the session before selecting another target. Check <see cref="IsDetached"/> after disposal.
/// </remarks>
public sealed class LocalDebuggerSession : IDisposable
{
	private readonly LuaStateIdentity _identity = LuaRuntime.CurrentStateIdentity;
	private readonly TargetProcessIncarnation _target;
	private bool _pausedBySession;
	private bool _busy;

	private LocalDebuggerSession(TargetProcessIncarnation target)
	{
		_target = target;
	}

	/// <summary>Local process identifier captured together with the process start time.</summary>
	public int ProcessId => _target.ProcessId;

	/// <summary>True after this owner confirmed detach or observed that the debugger had already stopped.</summary>
	public bool IsDetached
	{
		get;
		private set;
	}

	/// <summary>Starts CE's Windows debugger only for the specified, already selected local PID.</summary>
	/// <remarks>Failure after a host call may require checking CE manually. No alternate debugger is selected.</remarks>
	[RequiresPluginEnabled]
	public static bool TryStart(int expectedProcessId, [NotNullWhen(true)] out LocalDebuggerSession? session)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expectedProcessId);
		session = null;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		if (expectedProcessId == Environment.ProcessId ||
			TargetSelection.ObserveCurrent().Incarnation is not { } target || target.ProcessId != expectedProcessId ||
			!PushCommand(state, "debugProcess"u8) || !HasCommand(state, "detachIfPossible"u8) ||
			!Idle() || !TargetSelection.ValidateCurrent(target).IsCurrent)
		{
			return false;
		}

		LocalDebuggerSession candidate = new(target);
		state.PushInteger(1);
		bool returned = state.TryCall(1, 0).IsOk;
		if (candidate.TryObserve(out DebuggerObservation after) && after.IsDebugging && after.InterfaceCode == 1)
		{
			if (returned)
			{
				session = candidate;
				return true;
			}

			candidate.Dispose();
		}

		return false;
	}

	/// <summary>Reads the current stop state. No commands are issued.</summary>
	[RequiresPluginEnabled]
	public bool TryGetState(out DebuggerObservation observation)
	{
		observation = default;
		if (_busy || !TryObserve(out DebuggerObservation result) || !result.IsDebugging)
		{
			return false;
		}

		observation = result;
		return true;
	}

	/// <summary>Copies the existing breakpoint addresses for this session. Does not install breakpoints.</summary>
	[RequiresPluginEnabled]
	public InspectionStatus TryGetBreakpoints(Span<Address> destination, out int count)
	{
		count = 0;
		if (!TryGetState(out _))
		{
			return InspectionStatus.InvalidResult;
		}

		Address[] copy = new Address[destination.Length];
		InspectionStatus status = HostDiagnostics.TryGetBreakpoints(copy, out int written);
		if (!TryGetState(out _))
		{
			return InspectionStatus.InvalidResult;
		}

		if (status == InspectionStatus.Success)
		{
			copy.AsSpan(0, written).CopyTo(destination);
		}

		count = written;
		return status;
	}

	/// <summary>Pauses a running process once. Refuses an unrelated pause or a debugger stop.</summary>
	[RequiresPluginEnabled]
	public bool TryPause() => Change(Command.Pause);

	/// <summary>Resumes an owned pause, or continues a debugger stop with CE's normal run mode.</summary>
	[RequiresPluginEnabled]
	public bool TryResume() => Change(Command.Resume);

	/// <summary>Releases an owned pause before detaching. Returns false on an unconfirmed transition.</summary>
	[RequiresPluginEnabled]
	public bool TryDetach() => IsDetached || Change(Command.Detach);

	/// <summary>Attempts to detach. Verify <see cref="IsDetached"/> if cleanup matters to the caller.</summary>
	public void Dispose()
	{
		_ = TryDetach();
	}

	private bool Change(Command command)
	{
		if (_busy || IsDetached)
		{
			return false;
		}

		_busy = true;
		try
		{
			using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
			LuaState state = operation.State;
			using LuaFrame frame = new(state);
			if (!TryObserve(out DebuggerObservation current) || !current.IsDebugging)
			{
				return command == Command.Detach && IsDetached;
			}

			if (command == Command.Pause)
			{
				return Pause(state, current);
			}

			if ((current.IsBroken == true || current.IsPaused) && !Resume(state, current))
			{
				return false;
			}

			_pausedBySession = false;
			return command == Command.Resume || (PushCommand(state, "detachIfPossible"u8) && Current() &&
				state.TryCall(0, 0).IsOk && TryObserve(out DebuggerObservation after) && !after.IsDebugging);
		}
		finally
		{
			_busy = false;
		}
	}

	private bool Pause(LuaState state, DebuggerObservation current)
	{
		if (current.IsBroken == true || current.IsPaused)
		{
			return current.IsBroken == false && _pausedBySession;
		}

		if (!HasCommand(state, "unpause"u8) || !PushCommand(state, "pause"u8) || !Current())
		{
			return false;
		}

		_pausedBySession = true;
		return state.TryCall(0, 0).IsOk && TryObserve(out DebuggerObservation afterPause) &&
			   afterPause.IsDebugging && afterPause.IsPaused && afterPause.IsBroken == false;
	}

	private bool Resume(LuaState state, DebuggerObservation current)
	{
		bool broken = current.IsBroken == true;
		if (broken)
		{
			if (_pausedBySession || !PushCommand(state, "debug_continueFromBreakpoint"u8) ||
				!state.TryGetGlobal("co_run"u8).IsOk || !state.IsInteger(-1))
			{
				return false;
			}
		}
		else if (!_pausedBySession || !PushCommand(state, "unpause"u8))
		{
			return false;
		}

		return Current() && state.TryCall(broken ? 1 : 0, 0).IsOk && TryObserve(out DebuggerObservation after) &&
			   after.IsDebugging && !after.IsPaused && after.IsBroken == false;
	}

	private bool Current() => !IsDetached && LuaRuntime.CurrentStateIdentity == _identity &&
		TargetSelection.ValidateCurrent(_target).IsCurrent;

	private bool TryObserve(out DebuggerObservation observation)
	{
		observation = default;
		if (!Current() || InspectionDetails.TryGetDebuggerObservation(out DebuggerObservation observed) != InspectionStatus.Success ||
			!Current() || (observed.IsDebugging && observed.InterfaceCode != 1))
		{
			return false;
		}

		IsDetached = !observed.IsDebugging;
		observation = observed;
		return true;
	}

	private static bool Idle() => InspectionDetails.TryGetDebuggerObservation(out DebuggerObservation before) ==
		InspectionStatus.Success && !before.IsDebugging && !before.IsPaused;

	private static bool HasCommand(LuaState state, ReadOnlySpan<byte> name)
	{
		using LuaFrame frame = new(state);
		return PushCommand(state, name);
	}

	private static bool PushCommand(LuaState state, ReadOnlySpan<byte> name) =>
		state.TryGetGlobal(name).IsOk && state.IsFunction(-1);

	private enum Command
	{
		Pause,
		Resume,
		Detach
	}
}
