using System.Runtime.InteropServices;

namespace CheatEngine.SDK.Engine.Scanning.Values;

/// <summary>Copied details of a completed scan. Missing host properties remain unknown.</summary>
/// <param name="FoundCount">CE's own count for the last scan, when available.</param>
/// <param name="LastScanWasRegionScan">Whether the last scan was an unknown initial value scan.</param>
/// <param name="LastScanValue">The last value text as reported by CE, capped at 4,096 UTF-8 bytes.</param>
/// <param name="ValueTruncated">Whether the copied value was shortened at a UTF-8 boundary.</param>
/// <param name="LastScanType">CE's scan type text, for example <c>stFirstScan</c>.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct MemoryScanSummary(
	ulong? FoundCount,
	bool? LastScanWasRegionScan,
	string? LastScanValue,
	bool ValueTruncated,
	string? LastScanType);
