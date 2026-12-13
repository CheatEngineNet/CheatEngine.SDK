namespace CheatEngine.SDK.Engine.Inspection;

/// <summary>Read-only observations of the debugger and CE's target pause state.</summary>
/// <remarks>
///     These are sequential reads. The debugger can change state between observations. When no debugger is active,
///     debugger-specific flags are null. A paused target alone does not establish a breakpoint stop.
/// </remarks>
/// <param name="IsPaused">CE reports the target paused, which can include a breakpoint stop.</param>
/// <param name="IsDebugging">CE reports a started debugger.</param>
/// <param name="InterfaceCode">
///     The raw interface identifier, or null when absent. CE documents 1 as Windows, 2 as VEH, 3 as kernel,
///     4 as Mac native and 5 as GDB. Unknown identifiers are preserved.
/// </param>
/// <param name="CanBreak">Whether the debugger reports it can break, when active.</param>
/// <param name="IsBroken">Whether the debugger reports a halted thread, when active.</param>
/// <param name="WasStepping">Whether the debugger reports earlier single stepping, when active.</param>
public readonly record struct DebuggerObservation(
	bool IsPaused,
	bool IsDebugging,
	int? InterfaceCode,
	bool? CanBreak,
	bool? IsBroken,
	bool? WasStepping);
