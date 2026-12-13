using System;
using System.Text;
using System.Text.Unicode;

using CheatEngine.SDK.Engine.Inspection;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.Tables;

/// <summary>Validates table strings before allocating a managed copy.</summary>
internal static class TableText
{
	internal static InspectionStatus Read(LuaState state, int maximumBytes, out string text)
	{
		text = string.Empty;
		if (state.TypeOf(-1) != LuaType.String)
		{
			return InspectionStatus.InvalidResult;
		}

		if (state.RawLength(-1) > (nuint) maximumBytes)
		{
			return InspectionStatus.DestinationTooSmall;
		}

		if (!state.TryReadUtf8(-1, out ReadOnlySpan<byte> bytes) || !Utf8.IsValid(bytes) || bytes.Contains((byte) 0))
		{
			return InspectionStatus.InvalidResult;
		}

		text = Encoding.UTF8.GetString(bytes);
		return InspectionStatus.Success;
	}
}
