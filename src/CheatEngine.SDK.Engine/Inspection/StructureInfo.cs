namespace CheatEngine.SDK.Engine.Inspection;

/// <summary>A copy of a global structure definition at the time of inspection.</summary>
/// <param name="Name">The name as reported by Cheat Engine. Names need not be unique.</param>
/// <param name="Size">Size in bytes reported by the host.</param>
/// <param name="ElementCount">Number of elements, including overlapping entries.</param>
public readonly record struct StructureInfo(string Name, int Size, int ElementCount);
