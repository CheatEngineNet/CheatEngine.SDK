namespace CheatEngine.SDK.Engine.Runtime;

/// <summary>How an observed CE file version relates to this SDK's host reference builds.</summary>
/// <remarks>
///     This is a version comparison, not a qualification decision. A version match does not establish a binary's
///     identity, supported host architecture, ABI, runtime, or capability availability.
/// </remarks>
public enum CheatEngineHostVersionRelation : byte
{
	/// <summary>The full version was not observed.</summary>
	Unknown = 0,

	/// <summary>The version is older than the minimum reference build.</summary>
	BelowMinimum = 1,

	/// <summary>The version matches the minimum reference build; this alone does not qualify the host.</summary>
	MinimumReference = 2,

	/// <summary>The version is between the reference builds and is not qualified by this comparison.</summary>
	BetweenReferencesUnverified = 3,

	/// <summary>The version matches the newest observed reference build, not necessarily the newest upstream release.</summary>
	NewestObservedReference = 4,

	/// <summary>The version is newer than the newest observed reference and is unverified.</summary>
	NewerUnverified = 5
}
