using System;

namespace CheatEngine.SDK.Engine.AddressList;

/// <summary>A copy of a record's cached readability flag and in-progress activation duration.</summary>
public readonly record struct MemoryRecordDiagnostics
{
	/// <summary>Creates a point-in-time status that owns no host objects.</summary>
	/// <param name="cachedReadability">CE's last reported flag or null when unavailable.</param>
	/// <param name="processingMilliseconds">Elapsed asynchronous processing time or null when idle.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="processingMilliseconds" /> is negative.</exception>
	public MemoryRecordDiagnostics(bool? cachedReadability, long? processingMilliseconds)
	{
		if (processingMilliseconds is < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(processingMilliseconds));
		}

		CachedReadability = cachedReadability;
		ProcessingMilliseconds = processingMilliseconds;
	}

	/// <summary>Gets CE's cached flag, or null when absent. A false flag before the first value read is inconclusive.</summary>
	public bool? CachedReadability
	{
		get;
	}

	/// <summary>Gets elapsed activation time in milliseconds, or null when idle.</summary>
	public long? ProcessingMilliseconds
	{
		get;
	}
}
