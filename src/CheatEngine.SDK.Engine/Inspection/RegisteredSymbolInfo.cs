using CheatEngine.SDK.Engine.Values;

namespace CheatEngine.SDK.Engine.Inspection;

/// <summary>A copied entry from CE's user-defined symbol registry.</summary>
/// <param name="Name">The registered name.</param>
/// <param name="Address">The reported address, preserving all address bits.</param>
/// <param name="AllocationSize">Optional allocation size in bytes, including zero when reported.</param>
/// <param name="ProcessId">The optional process identifier reported by CE. This does not establish process identity.</param>
/// <param name="DoNotSave">Whether CE excludes the symbol when saving the table, or null if unspecified.</param>
public readonly record struct RegisteredSymbolInfo(
	string Name,
	Address Address,
	MemorySize? AllocationSize,
	int? ProcessId,
	bool? DoNotSave);
