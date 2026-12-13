using CheatEngine.SDK.Engine.Enums;
using CheatEngine.SDK.Engine.Scanning.Values;
using CheatEngine.SDK.Engine.Tests.Support;
using CheatEngine.SDK.Lua.State;
using CheatEngine.SDK.Tests.Shared.NativeLua;

namespace CheatEngine.SDK.Engine.Tests.Scanning.Values;

/// <summary>Owned scan metadata over CE-shaped Lua objects. No GUI scanner is consulted.</summary>
[Trait("Category", "NativeLua")]
public sealed class MemoryScanDetailsTests
{
	[Fact]
	public void Progress_requires_an_outstanding_scan_and_does_not_initialize_results()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState state = new();
		using HostScope scope = new(state);
		using MemoryScanSession session = Create(scope.State);
		Assert.Throws<MemoryScanStateException>(() => session.GetProgress());
		session.StartFirstScan(FirstScanRequest.ExactValue(VariableType.Dword, "100"));
		int top = scope.State.Top;
		Assert.Equal(new MemoryScanProgress(100, 75, 4), session.GetProgress());
		Assert.Equal(top, scope.State.Top);
		Assert.Equal(MemoryScanState.Scanning, session.State);
		Assert.Throws<MemoryScanStateException>(() => session.GetSummary());
		session.WaitForCompletion();
		Assert.Throws<MemoryScanStateException>(() => session.GetProgress());
		Assert.Equal(new MemoryScanSummary(4, false, "100", false, "stFirstScan"), session.GetSummary());
	}

	[Theory]
	[InlineData("progress = nil")]
	[InlineData("progress.TotalAddressesToScan = -1")]
	[InlineData("progress.CurrentlyScanned = nil")]
	[InlineData("progress.ResultsFound = '4'")]
	public void Malformed_progress_is_refused_without_losing_the_pending_wait(string setup)
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState state = new();
		using HostScope scope = new(state);
		using MemoryScanSession session = Create(scope.State);
		session.StartFirstScan(FirstScanRequest.ExactValue(VariableType.Dword, "100"));
		MemScanTestHost.Run(scope.State, setup);
		Assert.Equal(MemoryScanFailureKind.UnexpectedResult,
			Assert.Throws<MemoryScanException>(() => session.GetProgress()).FailureKind);
		session.WaitForCompletion();
		Assert.Equal(MemoryScanState.ResultsReady, session.State);
	}

	[Fact]
	public void Summary_distinguishes_optional_fields_and_bounds_multibyte_text()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState state = new();
		using HostScope scope = new(state);
		using MemoryScanSession session = Complete(scope.State);
		MemScanTestHost.Run(scope.State,
			"p.FoundCount = nil; p.LastScanValue = string.rep('a', 4095) .. 'λ'; p.LastScanWasRegionScan = nil");
		MemoryScanSummary summary = session.GetSummary();
		Assert.Null(summary.FoundCount);
		Assert.Null(summary.LastScanWasRegionScan);
		Assert.True(summary.ValueTruncated);
		Assert.Equal(new string('a', 4095), summary.LastScanValue);
		MemScanTestHost.Run(scope.State, "p.LastScanType = {}");
		Assert.Throws<MemoryScanException>(() => session.GetSummary());
	}

	[Fact]
	public void Saving_verifies_the_host_list_and_preserves_a_readable_scan()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState state = new();
		using HostScope scope = new(state);
		using MemoryScanSession session = Complete(scope.State);
		FakeHost.CreateObject(scope.State, "Object").Push(scope.State);
		Assert.True(scope.State.TrySetGlobal("handler"u8).IsOk);
		MemScanTestHost.Run(scope.State, "p.getSavedResultHandler = function(name) assert(name == 'Checkpoint_1') return handler end");
		long destroyed = FakeHost.DestroyedCount(scope.State);
		Assert.True(session.TrySaveResults("Checkpoint_1", TestContext.Current.CancellationToken));
		Assert.Equal(destroyed + 1, FakeHost.DestroyedCount(scope.State));
		Assert.False(session.TrySaveResults("checkpoint_1", TestContext.Current.CancellationToken));
		Assert.Equal(["FIRST", "Checkpoint_1"], session.GetSavedResults());
		MemScanTestHost.Run(scope.State, "p.saveCurrentResults = function() end");
		Assert.Throws<MemoryScanException>(() => session.TrySaveResults("ignored", TestContext.Current.CancellationToken));
		Assert.Equal(MemoryScanState.ResultsReady, session.State);
		session.Reset();
		Assert.Throws<MemoryScanStateException>(() => session.GetSavedResults());
	}

	[Fact]
	public void Unreadable_comparisons_are_not_offered_or_used_even_if_the_host_lists_them()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState state = new();
		using HostScope scope = new(state);
		using MemoryScanSession session = Complete(scope.State);
		MemScanTestHost.Run(scope.State, "p.getSavedResultHandler = function() return nil, 'missing file' end");
		CancellationToken token = TestContext.Current.CancellationToken;
		MemoryScanException error = Assert.Throws<MemoryScanException>(() => session.TrySaveResults("Broken", token));
		Assert.Equal(MemoryScanFailureKind.UnexpectedResult, error.FailureKind);
		Assert.Equal("FIRST", Assert.Single(session.GetSavedResults()));
		Assert.Throws<MemoryScanException>(() => session.TrySaveResults("BROKEN", token));
		NextScanRequest request = new(ScanOption.ExactValue, RoundingType.Rounded, "90", string.Empty, false,
			false, false, false, false, "broken");
		Assert.Throws<ArgumentException>(() => session.StartNextScan(request));
		Assert.Equal(MemoryScanState.ResultsReady, session.State);
		Assert.Equal(0, scope.State.Top);
	}

	[Theory]
	[InlineData("names = { [1] = 'a', [3] = 'b', [4] = 'c' }")]
	[InlineData("names = { [0] = 'a', [2] = 'b' }")]
	[InlineData("names = { true }")]
	[InlineData("names = { string.rep('a', 257) }")]
	[InlineData("names = { wrong = 'x' }")]
	public void Malformed_saved_names_are_not_published(string setup)
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState state = new();
		using HostScope scope = new(state);
		using MemoryScanSession session = Complete(scope.State);
		MemScanTestHost.Run(scope.State, setup);
		Assert.Throws<MemoryScanException>(() => session.GetSavedResults());
	}

	[Fact]
	public void Cancelled_reserved_or_invalid_saves_and_target_changes_do_not_write()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState state = new();
		using HostScope scope = new(state);
		using MemoryScanSession session = Complete(scope.State);
		MemScanTestHost.Run(scope.State, "names = { [0] = 'FIRST' }");
		Assert.Throws<ArgumentException>(() => session.TrySaveResults("first", TestContext.Current.CancellationToken));
		Assert.Throws<ArgumentException>(() => session.TrySaveResults("TmP", TestContext.Current.CancellationToken));
		Assert.Throws<ArgumentException>(() => session.TrySaveResults("unDO", TestContext.Current.CancellationToken));
		Assert.Throws<ArgumentException>(() => session.TrySaveResults("../name", TestContext.Current.CancellationToken));
		Assert.Throws<ArgumentException>(() => session.TrySaveResults(new string('a', 65), TestContext.Current.CancellationToken));
		Assert.Throws<OperationCanceledException>(() => session.TrySaveResults("canceled", new CancellationToken(true)));
		Assert.Equal("FIRST", Assert.Single(session.GetSavedResults()));
		MemScanTestHost.Run(scope.State, "opened_process_id = 0");
		Assert.Equal(MemoryScanFailureKind.TargetIdentityUnavailable,
			Assert.Throws<MemoryScanException>(() => session.TrySaveResults("other", TestContext.Current.CancellationToken)).FailureKind);
	}

	[Fact]
	public void A_context_change_after_saving_is_not_reported_as_a_preflight_refusal()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState state = new();
		using HostScope scope = new(state);
		using MemoryScanSession session = Complete(scope.State);
		MemScanTestHost.Run(scope.State, """
			p.saveCurrentResults = function(name)
			  table.insert(names, name)
			  opened_process_id = 0
			  p.getSavedResultList = function() error('must not enumerate a replacement target') end
			end
			""");
		MemoryScanException error = Assert.Throws<MemoryScanException>(() =>
			session.TrySaveResults("changed", TestContext.Current.CancellationToken));
		Assert.Equal(MemoryScanFailureKind.UnexpectedResult, error.FailureKind);
		Assert.Equal(0, scope.State.Top);
	}

	private static MemoryScanSession Complete(LuaState state)
	{
		MemoryScanSession session = Create(state);
		session.StartFirstScan(FirstScanRequest.ExactValue(VariableType.Dword, "100"));
		session.WaitForCompletion();
		return session;
	}

	private static MemoryScanSession Create(LuaState state)
	{
		MemoryScanSession session = MemScanTestHost.CreateSession(state);
		MemScanTestHost.Run(state, """
			p = debug.getuservalue(factory_scan).props
			names = { 'FIRST' }
			progress = { TotalAddressesToScan = 100, CurrentlyScanned = 75, ResultsFound = 4 }
			p.getProgress = function() return progress end
			p.getSavedResultList = function() return names end
			p.saveCurrentResults = function(name) table.insert(names, name) end
			p.FoundCount = 4
			p.LastScanWasRegionScan = false
			p.LastScanValue = '100'
			p.LastScanType = 'stFirstScan'
			""");
		return session;
	}
}
