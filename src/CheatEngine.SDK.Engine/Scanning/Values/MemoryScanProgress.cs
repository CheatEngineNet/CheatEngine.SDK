using System.Runtime.InteropServices;

namespace CheatEngine.SDK.Engine.Scanning.Values;

/// <summary>A copied sample from the session's scanner. Only a successful wait establishes completion.</summary>
/// <param name="TotalAddressesToScan">Work reported by CE. The total may still be zero at startup.</param>
/// <param name="CurrentlyScanned">Work completed when CE sampled the scan.</param>
/// <param name="ResultsFound">Matches reported so far. The final count comes from the initialized found list.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct MemoryScanProgress(ulong TotalAddressesToScan, ulong CurrentlyScanned, ulong ResultsFound);
