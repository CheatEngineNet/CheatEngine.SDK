using System;

using CheatEngine.SDK.Lua.Calls;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Lua.Runtime;

/// <summary>
///     An admitted, stack-bound Lua operation: its <see cref="State" /> remains usable until <see cref="Dispose" />
///     returns, while a host lifecycle transition waits for it to finish.
/// </summary>
/// <remarks>
///     Acquire this value with <see cref="LuaRuntime.AcquireOperation()" /> and use the pattern
///     <c>using var operation = LuaRuntime.AcquireOperation(); var state = operation.State;</c>. The operation begins
///     before the host state provider runs and ends only when disposed, so it covers every stack operation and resource
///     publication in the body. It is a <c>ref struct</c>: do not copy, store, box, capture or await across it. Lua work
///     is synchronous and thread-affine; dispose on the acquiring thread before returning to the host. The lease is a
///     lifecycle admission, not a cross-plugin or process-wide Lua lock: distinct state pointers can still share one
///     underlying Lua universe.
/// </remarks>
public ref struct LuaRuntimeOperation
{
	private bool _admitted;

	internal LuaRuntimeOperation(LuaState state, bool admitted)
	{
		State = state;
		_admitted = admitted;
	}

	/// <summary>Gets the Lua state acquired for this operation on the calling thread.</summary>
	public LuaState State
	{
		get;
	}

	/// <summary>
	///     Runs a trusted text chunk under Lua error protection and restores the original stack on return.
	/// </summary>
	/// <param name="source">UTF-8 Lua source.</param>
	/// <param name="chunkName">UTF-8 name for diagnostics, or an empty span for the default name.</param>
	/// <param name="errorMessage">A managed copy of the Lua error message on failure, otherwise null.</param>
	/// <returns>The load or call status. Any values returned by the chunk are discarded.</returns>
	/// <exception cref="InvalidOperationException">The operation has no active Lua admission.</exception>
	/// <remarks>
	///     Call on the acquiring thread before disposal. Error protection does not isolate a script or roll back its
	///     side effects. Keep authorization checks at the caller.
	/// </remarks>
	public readonly LuaStatus TryExecuteChunk(ReadOnlySpan<byte> source, ReadOnlySpan<byte> chunkName,
		out string? errorMessage)
	{
		if (!_admitted || State.IsNull)
		{
			throw new InvalidOperationException("An active Lua operation is required.");
		}

		using LuaFrame frame = new(State);
		LuaStatus status = State.TryExecute(source, 0, chunkName);
		errorMessage = status.IsOk ? null : LuaError.FromStack(State, status).Message;
		return status;
	}

	/// <summary>
	///     Ends the operation admission. Idempotent for the same value; callers should rely on a <see langword="using" />
	///     scope
	///     instead of invoking it directly.
	/// </summary>
	public void Dispose()
	{
		if (!_admitted)
		{
			return;
		}

		_admitted = false;
		LuaRuntime.ExitOperation();
	}
}
