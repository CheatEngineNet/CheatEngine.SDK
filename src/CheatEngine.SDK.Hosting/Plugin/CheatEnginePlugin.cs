using System;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Annotations.Threading;
using CheatEngine.SDK.Hosting.Bootstrap;
using CheatEngine.SDK.Hosting.Context;
using CheatEngine.SDK.Hosting.Diagnostics;

namespace CheatEngine.SDK.Hosting.Plugin;

/// <summary>
///     The base class of a Cheat Engine plugin. A plugin author derives one class from it, marks that class with
///     <c>[CheatEnginePlugin("display name")]</c> and gives it a public parameterless constructor; the entry-point
///     generator and <see cref="PluginHost" /> do the rest.
/// </summary>
/// <remarks>
///     <para>
///         <b>Lifecycle.</b> The instance is created by <see cref="IPluginFactory.Create" /> the first time Cheat Engine
///         enables the plugin, after the Lua API has been bound and checked but <i>before</i> the ambient runtime binding
///         (<c>CheatEngine.SDK.Lua.Runtime.LuaRuntime</c>) is attached: no SDK API is usable from the constructor,
///         field initializers or a
///         static constructor, and one that is tried there fails with an exception that turns the enable into a failure
///         reported to Cheat Engine. While the host retains the loaded Hosting assembly instance, the same instance is
///         reused for every later enable and a disable/enable cycle calls <see cref="OnDisable" /> then
///         <see cref="OnEnable" /> again on it. The host loader's unload or load-context policy is not an SDK promise;
///         see the Hosting coexistence qualification notes before assuming cross-plugin isolation.
///     </para>
///     <para>
///         <b>Threads.</b> Cheat Engine calls the lifecycle callbacks from its main (GUI) thread; that thread is captured
///         as
///         the main thread when the plugin is enabled. Hosting requires the later disable callback to arrive on that
///         same captured thread; a wrong-thread disable is refused before cleanup because GUI-bound work could not be
///         drained safely.
///     </para>
///     <para>
///         <b>Failures.</b> An exception thrown by <see cref="OnEnable" /> makes the enable fail (Cheat Engine is told
///         <c>FALSE</c>, the runtime binding is withdrawn, the exception is logged through <see cref="HostLog" />); one
///         thrown
///         by <see cref="OnDisable" /> is logged, then cleanup completes and Cheat Engine is told <c>TRUE</c> so its
///         bookkeeping matches the disabled plugin. No exception ever reaches Cheat Engine.
///     </para>
/// </remarks>
public abstract class CheatEnginePlugin
{
	/// <summary>Initializes the plugin. Runs before the plugin is enabled: do not use SDK APIs here.</summary>
	protected CheatEnginePlugin()
	{
	}

	/// <summary>
	///     Gets the context of the current enable. Available from <see cref="OnEnable" /> until the end of
	///     <see cref="OnDisable" />. Prefer the context passed to each callback when creating services for that enable.
	/// </summary>
	/// <exception cref="InvalidOperationException">
	///     The plugin is not enabled (called from the constructor, or after a
	///     disable).
	/// </exception>
	[RequiresPluginEnabled]
	protected static PluginContext Context => PluginHost.RequireContext();

	/// <summary>
	///     Begins shutdown for a failed <see cref="OnEnable" /> activation before its owner releases resources that need
	///     the attached runtime.
	/// </summary>
	/// <remarks>
	///     Call this only from an <see cref="OnEnable" /> failure handler that will rethrow after its synchronous cleanup.
	///     It closes general main-thread admission and cancels <see cref="PluginContext.ShutdownToken" />, while preserving
	///     the lifecycle callback's inline main-thread cleanup path until <see cref="OnEnable" /> returns. A call that
	///     returns normally from <see cref="OnEnable" /> after this method is rejected as a failed enable.
	///     Call directly from the failure handler, outside nested <c>MainThread.Invoke</c> work: that work holds an
	///     admission lease which rollback would otherwise wait for before the caller could return.
	/// </remarks>
	/// <exception cref="InvalidOperationException">
	///     The caller is not the current plugin's main-thread <see cref="OnEnable" /> callback, or is inside nested
	///     main-thread dispatch work.
	/// </exception>
	[RunsOnMainThread]
	protected static void BeginFailedEnableRollback()
	{
		PluginHost.BeginFailedEnableRollback(Context);
	}

	/// <summary>
	///     Called by the host each time Cheat Engine enables the plugin, on the main thread, with the Lua API bound and
	///     the runtime binding attached. Register Lua functions, menus and callbacks here.
	/// </summary>
	/// <param name="context">
	///     The new context for this enable. Pass it to components that need the plugin id, main thread, or shutdown
	///     token. The host can reuse this plugin instance, but each enable gets a distinct context.
	/// </param>
	/// <remarks>
	///     Throwing fails this enable. Release partially acquired resources before throwing, as the host does not
	///     call <see cref="OnDisable" /> for a failed enable. The exception is logged and does not reach Cheat Engine.
	/// </remarks>
	[RunsOnMainThread]
	protected internal abstract void OnEnable(PluginContext context);

	/// <summary>
	///     Called by the host each time Cheat Engine disables the plugin, on the main thread, while the Lua API and the
	///     runtime binding are still usable. Release what <see cref="OnEnable" /> created; the runtime binding is
	///     withdrawn right after this method returns and every remaining Lua callback is neutralized then.
	/// </summary>
	/// <param name="context">
	///     The same context passed to the successful <see cref="OnEnable" />. Its shutdown token has been cancelled.
	///     Finish cleanup synchronously and do not reuse this context on the next enable.
	/// </param>
	/// <remarks>
	///     Throwing is logged and cleanup continues. Cheat Engine is told the plugin is disabled only when cleanup,
	///     including Lua detachment, completes successfully; a detach failure returns <c>FALSE</c> and leaves the host
	///     lifecycle in <c>Disabling</c>.
	/// </remarks>
	[RunsOnMainThread]
	protected internal abstract void OnDisable(PluginContext context);
}
