using System.Runtime.InteropServices;

using CheatEngine.SDK.Engine.Values;

namespace CheatEngine.SDK.Engine.Assembly;

/// <summary>CE's estimated function boundaries. No assumption is made about inclusion of the end address.</summary>
/// <param name="Start">The start reported by <c>getFunctionRange</c>.</param>
/// <param name="End">The stop address reported by CE.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct EstimatedFunctionRange(Address Start, Address End);
