namespace CheatEngine.SDK.Engine.Inspection;

/// <summary>A copied structure field. This describes the layout without reading a process or following pointers.</summary>
/// <param name="Name">The host's field name, which can be empty.</param>
/// <param name="Offset">The byte offset from the structure's start.</param>
/// <param name="ByteSize">The size returned by the field's <c>getBytesize()</c> method.</param>
/// <param name="VariableTypeCode">The raw CE <c>Vartype</c> code. Unknown codes are preserved.</param>
public readonly record struct StructureElementInfo(string Name, int Offset, int ByteSize, int VariableTypeCode);
