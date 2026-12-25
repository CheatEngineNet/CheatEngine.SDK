using System.Globalization;

using CheatEngine.SDK.Annotations.Lua;
using CheatEngine.SDK.Engine.Inspection;

namespace LivePlugin;

/// <summary>
///     The <c>[LuaFunction]</c>s this plugin registers: Lua-callable diagnostics, reachable from Cheat Engine's
///     Lua console once the plugin is enabled, for a person at that console to call by hand.
///     <see cref="CheatEngineSdkLivePlugin.OnEnable" /> registers them through the generator's <c>RegisterLuaFunctions</c>
///     ;
///     <see cref="CheatEngineSdkLivePlugin.OnDisable" /> unregisters them through <c>UnregisterLuaFunctions</c>.
/// </summary>
internal static partial class LiveFunctions
{
	private static long s_pingCount;

	/// <summary>Reads one field from the current host's global structure list without touching a target.</summary>
	/// <param name="index">Zero-based global structure index.</param>
	/// <param name="field">Zero-based field position.</param>
	/// <returns>The read status or the structure name, field name, byte offset, size and CE variable type.</returns>
	[LuaFunction("cheatengine_sdk_live_field")]
	public static string ReadField(int index, int field)
	{
		StructureElementInfo[] fields = new StructureElementInfo[1];
		InspectionStatus status = StructureCatalog.TryReadElements(index, field, fields, out StructureInfo header, out int count);
		if (status != InspectionStatus.Success || count == 0)
		{
			return status == InspectionStatus.Success ? "End" : status.ToString();
		}

		StructureElementInfo item = fields[0];
		return string.Create(CultureInfo.InvariantCulture,
			$"{header.Name}.{item.Name} offset={item.Offset} bytes={item.ByteSize} type={item.VariableTypeCode}");
	}

	/// <summary>Lua: <c>cheatengine_sdk_live_ping()</c>. Increments and returns a process-lifetime counter.</summary>
	/// <returns>The counter, after incrementing.</returns>
	[LuaFunction("cheatengine_sdk_live_ping")]
	public static long Ping()
	{
		return Interlocked.Increment(ref s_pingCount);
	}

	/// <summary>Lua: <c>cheatengine_sdk_live_status()</c>. A one-line status string for a human at the Lua console.</summary>
	/// <returns>The status text.</returns>
	[LuaFunction("cheatengine_sdk_live_status")]
	public static string Status()
	{
		return string.Create(
			CultureInfo.InvariantCulture,
			$"CheatEngine.SDK Live Plugin enabled; cheatengine_sdk_live_ping has been called {Volatile.Read(ref s_pingCount)} time(s).");
	}
}
