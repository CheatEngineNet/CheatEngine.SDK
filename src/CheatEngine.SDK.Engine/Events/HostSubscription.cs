using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Engine.AddressList;
using CheatEngine.SDK.Lua.Callbacks;
using CheatEngine.SDK.Lua.References;
using CheatEngine.SDK.Lua.Runtime;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.Events;

/// <summary>An owned callback on the current CE Lua state. Dispose on the host thread outside the handler.</summary>
/// <remarks>Callbacks carry a notification only. Read a fresh snapshot to observe the current value.
/// The SDK stops admitting callbacks before unregistering the host object during shutdown.</remarks>
public sealed class HostSubscription : IDisposable
{
	private readonly LuaHostSubscription _owner;

	private HostSubscription(LuaHostSubscription owner)
	{
		_owner = owner;
	}

	/// <summary>Whether the subscription has completed teardown.</summary>
	public bool IsDisposed => _owner.IsDisposed;

	/// <summary>The last exception thrown by the handler, if any.</summary>
	public Exception? LastCallbackException => _owner.LastCallbackException;

	/// <summary>The error from the single teardown attempt, if the host rejected it.</summary>
	public Exception? LastCleanupException => _owner.LastUnregisterException;

	/// <summary>Registers a repeating timer. The interval must be a positive number of milliseconds.</summary>
	[RequiresPluginEnabled]
	public static bool TryStartTimer(int milliseconds, Action tick, [NotNullWhen(true)] out HostSubscription? subscription)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(milliseconds);
		return Register(tick, Timer, [milliseconds], out subscription);
	}

	/// <summary>Registers a repeating shortcut of one to five distinct Windows virtual keys in the range 1–254.</summary>
	[RequiresPluginEnabled]
	public static bool TryRegisterHotkey(ReadOnlySpan<int> keys, Action handler, [NotNullWhen(true)] out HostSubscription? subscription)
	{
		if (keys.Length is < 1 or > 5)
		{
			throw new ArgumentOutOfRangeException(nameof(keys));
		}

		for (int i = 0; i < keys.Length; i++)
		{
			if (keys[i] is < 1 or > 254 || keys[..i].Contains(keys[i]))
			{
				throw new ArgumentException("Expected distinct virtual keys from 1 to 254.", nameof(keys));
			}
		}

		return Register(handler, Hotkey, keys.ToArray(), out subscription);
	}

	/// <summary>Observes an existing record. Refuses to replace a handler already assigned to the chosen event.</summary>
	/// <param name="id">ID in the current table.</param>
	/// <param name="userEditsOnly">Choose the user edit event instead of every value change.</param>
	/// <param name="handler">Notification with no borrowed host objects.</param>
	/// <param name="subscription">The unregister owner on success.</param>
	[RequiresPluginEnabled]
	public static bool TryWatchRecord(MemoryRecordId id, bool userEditsOnly, Action handler,
		[NotNullWhen(true)] out HostSubscription? subscription)
	{
		return Register(handler, Record, [id.Value, userEditsOnly ? 1 : 0], out subscription);
	}

	/// <summary>Stops delivery and removes this registration. Disposal from the handler itself is rejected.</summary>
	public void Dispose()
	{
		_owner.Dispose();
	}

	private static bool Register(Action handler, string factory, int[] arguments,
		[NotNullWhen(true)] out HostSubscription? subscription)
	{
		ArgumentNullException.ThrowIfNull(handler);
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		subscription = null;
		if (!LuaHostSubscription.TryRegister(operation.State, handler,
				(state, callback) => Install(state, callback, factory, arguments), out LuaHostSubscription? owner))
		{
			return false;
		}

		subscription = new HostSubscription(owner!);
		return true;
	}

	// Each fixed factory returns a cleanup closure before it creates any CE object. Root teardown before starting
	// delivery so even a failed property assignment cannot leave an unowned registration.
	private static unsafe Action<LuaState>? Install(LuaState state, Action callback, string factory, int[] arguments)
	{
		using LuaFrame frame = new(state);
		if (!LuaCallback.TryCreate(state, new LuaNativeFunction(&Notify), callback, out LuaCallback<Action>? bridge).IsOk || bridge is null)
		{
			return null;
		}

		bool published = false;
		LuaRef? cleanup = null;
		try
		{
			if (!state.TryLoad(System.Text.Encoding.UTF8.GetBytes(factory)).IsOk || !bridge.TryPush(state))
			{
				return null;
			}

			foreach (int argument in arguments)
			{
				state.PushInteger(argument);
			}

			if (!state.TryCall(arguments.Length + 1, 2).IsOk || !state.IsFunction(-1) || !state.IsFunction(-2))
			{
				return null;
			}

			cleanup = state.CreateRef();
			void Unregister(LuaState current) => Remove(current, cleanup, bridge);
			if (!state.TryCall(0, 1).IsOk || state.TypeOf(-1) != LuaType.Boolean || !state.ToBoolean(-1))
			{
				return null;
			}

			published = true;
			return Unregister;
		}
		finally
		{
			if (!published)
			{
				Remove(state, cleanup, bridge);
			}
		}
	}

	private static void Remove(LuaState state, LuaRef? cleanup, LuaCallback<Action> bridge)
	{
		using LuaFrame frame = new(state);
		try
		{
			if (cleanup is not null && (!state.TryPushRef(cleanup) || !state.TryCall(0, 0).IsOk))
			{
				throw new InvalidOperationException("Cheat Engine rejected subscription cleanup.");
			}
		}
		finally
		{
			try
			{
				cleanup?.Release(state);
			}
			finally
			{
				bridge.Release(state);
			}
		}
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static int Notify(nint handle)
	{
		LuaState state = new(handle);
		try
		{
			if (LuaThunk.TryGetState(state, out Action? callback))
			{
				callback();
			}

			return 0;
		}
		catch (Exception exception)
		{
			return LuaThunk.Fail(state, exception);
		}
	}

	private const string Timer = """
		local notify, interval = ...
		local timer
		return function()
		  timer = assert(createTimer(nil, false))
		  timer.Interval = interval
		  timer.OnTimer = notify
		  timer.Enabled = true
		  return true
		end, function()
		  if timer then timer.destroy() end
		end
		""";

	private const string Hotkey = """
		local notify, keys = select(1, ...), {select(2, ...)}
		local shortcut
		return function()
		  shortcut = assert(createHotkey(notify, keys))
		  return true
		end, function()
		  if shortcut then shortcut.destroy() end
		end
		""";

	private const string Record = """
		local notify, id, onlyUser = ...
		local event = onlyUser == 1 and 'OnValueChangedByUser' or 'OnValueChanged'
		local function find() return getAddressList().getMemoryRecordByID(id) end
		local registered
		local function changed() if notify then notify() end end
		return function()
		  local record = find()
		  if not record or record[event] ~= nil then return false end
		  record[event] = changed
		  registered = record[event]
		  return registered ~= nil
		end, function()
		  notify = nil
		  if not registered then return end
		  local record = find()
		  if record and record[event] == registered then record[event] = nil end
		end
		""";
}
