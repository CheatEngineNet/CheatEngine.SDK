using System.Diagnostics;
using System.Text;

using CheatEngine.SDK.Engine.Debugging;
using CheatEngine.SDK.Engine.Inspection;
using CheatEngine.SDK.Engine.Tests.Support;
using CheatEngine.SDK.Engine.Values;
using CheatEngine.SDK.Tests.Shared.NativeLua;

namespace CheatEngine.SDK.Engine.Tests.Debugging;

/// <summary>CE calls are Lua doubles. The child supplies only a stable PID and start time for target validation.</summary>
[Trait("Category", "NativeLua")]
public sealed class LocalDebuggerSessionTests
{
	[Fact]
	public void Unqualified_selection_and_self_debugging_are_refused_before_any_host_command()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, "function getOpenedProcessID() return 0 end function debugProcess() touched=true end"u8);
		Assert.False(LocalDebuggerSession.TryStart(Environment.ProcessId, out _));
		Assert.False(LocalDebuggerSession.TryStart(17, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => LocalDebuggerSession.TryStart(0, out _));
		EngineTest.Run(scope.State, "assert(not touched)"u8);
	}

	[Fact]
	public void Session_owns_only_its_pause_and_never_acts_on_a_replacement()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		// With input redirected the fixture waits for EOF. No commands are sent. Close the pipe on every exit.
		using Process fixture = Process.Start(new ProcessStartInfo
		{
			FileName = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/bin/cat",
			Arguments = OperatingSystem.IsWindows() ? "/d /q" : string.Empty,
			UseShellExecute = false,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true
		})!;
		using StreamWriter input = fixture.StandardInput;
		EngineTest.Run(scope.State, Encoding.UTF8.GetBytes($"pid={fixture.Id}"));
		EngineTest.Run(scope.State, FakeHost.LocalTargetBackendChunk);
		EngineTest.Run(scope.State, Debugger);
		Assert.False(LocalDebuggerSession.TryStart(fixture.Id, out _));
		EngineTest.Run(scope.State, "assert(starts==0) debugging=false"u8);
		Assert.True(LocalDebuggerSession.TryStart(fixture.Id, out LocalDebuggerSession? session));
		using (session)
		{
			Address[] points = new Address[2];
			Assert.Equal(InspectionStatus.Success, session.TryGetBreakpoints(points, out int count));
			Assert.Equal(2, count);
			Assert.Equal(new Address(99), points[1]);
			EngineTest.Run(scope.State, "paused=true"u8);
			Assert.False(session.TryResume());
			EngineTest.Run(scope.State, "assert(paused and resumes==0) paused=false broken=true"u8);
			Assert.True(session.TryResume());
			Assert.True(session.TryPause());
			Assert.True(session.TryPause());
			EngineTest.Run(scope.State, "saved=pid pid=0"u8);
			Assert.False(session.TryDetach());
			EngineTest.Run(scope.State, "assert(paused and debugging and resumes==0) pid=saved"u8);
			Assert.True(session.TryDetach());
		}

		input.Close();
		Assert.True(fixture.WaitForExit(5_000));
		EngineTest.Run(scope.State, "assert(not debugging and not paused and pauses==1 and resumes==1 and detaches==1)"u8);
	}

	private static ReadOnlySpan<byte> Debugger => """
		starts=0 pauses=0 resumes=0 detaches=0 co_run=9
		paused=false debugging=true broken=false
		function getOpenedProcessID() return pid end
		function debugProcess(n) assert(n==1) starts=starts+1 debugging=true end
		function debug_isDebugging() return debugging end
		function debug_getCurrentDebuggerInterface() return 1 end
		function debug_canBreak() return true end
		function debug_isBroken() return broken end
		function debug_isStepping() return false end
		function debug_getBreakpointList() return {45,99} end
		function isPaused() return paused or broken end
		function pause() pauses=pauses+1 paused=true end
		function unpause() resumes=resumes+1 paused=false end
		function debug_continueFromBreakpoint(mode) assert(mode==co_run) broken=false end
		function detachIfPossible() detaches=detaches+1 debugging=false end
		"""u8;
}
