using System.Collections.Immutable;

using CheatEngine.SDK.Engine.Values;

namespace CheatEngine.SDK.Engine.Assembly;

/// <summary>Copied fields from one private CE disassembler. The decoder is released before returning.</summary>
/// <param name="Address">The validated address of the decoded instruction.</param>
/// <param name="Prefix">
///     Prefix text reported by CE, an empty string when CE explicitly reports no prefix, or null when the
///     decoder does not export the field. The opcode alone can omit prefix information on those hosts.
/// </param>
/// <param name="Opcode">The opcode without operands.</param>
/// <param name="Parameters">The formatted operand text, or an empty string when absent.</param>
/// <param name="Description">CE's description of the instruction, or an empty string when absent.</param>
/// <param name="Bytes">A copy of the instruction bytes reported by the decoder.</param>
public readonly record struct DecodedInstruction(
	Address Address,
	string? Prefix,
	string Opcode,
	string Parameters,
	string Description,
	ImmutableArray<byte> Bytes);
