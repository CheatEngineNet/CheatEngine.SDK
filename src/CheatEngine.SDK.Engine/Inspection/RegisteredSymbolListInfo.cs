namespace CheatEngine.SDK.Engine.Inspection;

/// <summary>Copied details of a registered CE symbol list, without its handle or contents.</summary>
/// <param name="Name">The label, possibly empty, or null if CE supplied none.</param>
/// <param name="ProcessId">The reported list PID, or null if unspecified. This is not a process identity.</param>
public readonly record struct RegisteredSymbolListInfo(string? Name, int? ProcessId);
