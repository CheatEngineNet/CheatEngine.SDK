using System;
using System.Text;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Engine.Inspection;
using CheatEngine.SDK.Lua.CompilerServices;
using CheatEngine.SDK.Lua.Marshalling;
using CheatEngine.SDK.Lua.References;
using CheatEngine.SDK.Lua.Runtime;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.Tables;

public static partial class CheatTableFiles
{
	private static readonly LuaRef SFindTableFile = new();
	private static readonly UTF8Encoding SNameEncoding = new(false, true);

	/// <summary>Maximum UTF-8 bytes in an embedded file name.</summary>
	public const int MaximumAttachmentNameBytes = 4096;

	/// <summary>Looks up an embedded table file without opening its stream or writing to disk.</summary>
	/// <param name="name">The exact embedded name, limited to <see cref="MaximumAttachmentNameBytes" /> UTF-8 bytes.</param>
	/// <param name="attachment">A copy of the metadata, or default on failure.</param>
	/// <returns>The read status. A missing file reports <see cref="InspectionStatus.NotFound" />.</returns>
	/// <exception cref="ArgumentException">The name is blank, malformed, contains a NUL or exceeds the size limit.</exception>
	[RequiresPluginEnabled]
	public static InspectionStatus TryFindAttachment(string name, out TableAttachmentInfo attachment)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		if (name.Length > MaximumAttachmentNameBytes || name.Contains('\0') ||
			SNameEncoding.GetByteCount(name) > MaximumAttachmentNameBytes)
		{
			throw new ArgumentException("Expected a bounded embedded file name without NUL characters.", nameof(name));
		}

		attachment = default;
		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		LuaGlobalPushStatus lookup = LuaGlobalFunctions.TryPushWithStatus(state, SFindTableFile, "findTableFile"u8);
		if (lookup != LuaGlobalPushStatus.Success)
		{
			return lookup == LuaGlobalPushStatus.Unavailable
				? InspectionStatus.GlobalUnavailable
				: InspectionStatus.LuaFailure;
		}

		if (!state.TryPushString(SNameEncoding.GetBytes(name)).IsOk || !state.TryCall(1, 1).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		if (state.IsNil(-1))
		{
			return InspectionStatus.NotFound;
		}

		if (!state.IsTable(-1) && !state.IsUserdata(-1))
		{
			return InspectionStatus.InvalidResult;
		}

		if (!state.TryGetField(-1, "Name"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		InspectionStatus status = TableText.Read(state, MaximumAttachmentNameBytes, out string actualName);
		if (status != InspectionStatus.Success)
		{
			return status;
		}

		state.Pop(1);
		if (!state.TryGetField(-1, "DoNotSave"u8).IsOk)
		{
			return InspectionStatus.LuaFailure;
		}

		if (string.IsNullOrWhiteSpace(actualName) || !BooleanMarshaller.TryRead(state, -1, out bool doNotSave))
		{
			return InspectionStatus.InvalidResult;
		}

		attachment = new TableAttachmentInfo(actualName, doNotSave);
		return InspectionStatus.Success;
	}
}
