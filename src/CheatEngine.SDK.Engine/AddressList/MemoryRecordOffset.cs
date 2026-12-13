namespace CheatEngine.SDK.Engine.AddressList;

/// <summary>One pointer offset in CE's original index order.</summary>
/// <param name="Value">The numeric value returned by CE.</param>
/// <param name="Expression">The original offset text, which may contain a symbol.</param>
public readonly record struct MemoryRecordOffset(long Value, string Expression);
