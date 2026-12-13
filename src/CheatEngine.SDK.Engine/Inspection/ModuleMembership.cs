namespace CheatEngine.SDK.Engine.Inspection;

/// <summary>Two independent observations of how CE classifies an address for the current target.</summary>
/// <param name="InModule">The result of <c>inModule</c>.</param>
/// <param name="InSystemModule">The result of <c>inSystemModule</c>.</param>
public readonly record struct ModuleMembership(bool InModule, bool InSystemModule);
