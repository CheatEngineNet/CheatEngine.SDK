using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text;
using System.Threading;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Annotations.Threading;
using CheatEngine.SDK.Engine.Objects;
using CheatEngine.SDK.Lua.Calls;
using CheatEngine.SDK.Lua.Marshalling;
using CheatEngine.SDK.Lua.Runtime;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.Scanning.Values;

public sealed partial class MemoryScanSession
{
	private const string ProgressOperation = "MemoryScan.GetProgress";
	private const string SummaryOperation = "MemoryScan.GetSummary";
	private const string ListOperation = "MemoryScan.GetSavedResults";
	private const string SaveOperation = "MemoryScan.SaveResults";
	private const int MaximumNames = 1024;

	// CE can list a name even if it failed to copy one of the files. A failed confirmation
	// must never make that name available for comparison during this scan.
	private HashSet<string>? _unconfirmedResults;

	/// <summary>Samples this scanner without waiting, pumping messages or initializing the found list.</summary>
	/// <returns>The counters at the time of the call. A sample is also valid if CE finished before it was read.</returns>
	/// <exception cref="MemoryScanStateException">There is no outstanding scan or the session was reentered.</exception>
	/// <exception cref="MemoryScanException">The context changed or CE could not supply all three counters.</exception>
	[MainThreadOnly]
	[RequiresPluginEnabled]
	public MemoryScanProgress GetProgress()
	{
		return WithScanner(ProgressOperation, MemoryScanState.Scanning, static (state, scanner) =>
		{
			CheckCall(state, scanner.TryCallMethod(state, "getProgress"u8, 0, 1), ProgressOperation);
			if (!state.IsTable(-1))
			{
				throw InvalidDetail(ProgressOperation);
			}

			return new MemoryScanProgress(ReadCounter(state, "TotalAddressesToScan"u8),
				ReadCounter(state, "CurrentlyScanned"u8), ReadCounter(state, "ResultsFound"u8));
		});
	}

	/// <summary>Reads the most recent completed scan's metadata without materializing any result rows.</summary>
	/// <returns>A snapshot. A missing property is distinct from an empty string, zero or false.</returns>
	/// <exception cref="MemoryScanStateException">The results are unavailable or the session was reentered.</exception>
	/// <exception cref="MemoryScanException">The context changed or CE returned malformed metadata.</exception>
	[MainThreadOnly]
	[RequiresPluginEnabled]
	public MemoryScanSummary GetSummary()
	{
		return WithScanner(SummaryOperation, MemoryScanState.ResultsReady, (state, scanner) =>
		{
			ulong? count = PushSummaryProperty(state, scanner, "FoundCount"u8)
				? ReadCount(state, SummaryOperation)
				: null;
			bool? region = null;
			if (PushSummaryProperty(state, scanner, "LastScanWasRegionScan"u8))
			{
				region = state.TypeOf(-1) == LuaType.Boolean ? state.ToBoolean(-1) : throw InvalidDetail(SummaryOperation);
			}

			bool truncated = false;
			string? value = PushSummaryProperty(state, scanner, "LastScanValue"u8)
				? ReadSummaryText(state, 4096, out truncated)
				: null;
			string? type = PushSummaryProperty(state, scanner, "LastScanType"u8)
				? ReadSummaryText(state, 128, out _)
				: null;
			if (count is null && region is null && value is null && type is null)
			{
				throw InvalidDetail(SummaryOperation);
			}

			return new MemoryScanSummary(count, region, value, truncated, type);
		});
	}

	/// <summary>Copies the scanner's saved comparison names, including FIRST if CE lists it.</summary>
	/// <returns>At most 1,024 ordered names. A reset makes earlier names stale.</returns>
	/// <exception cref="MemoryScanStateException">The results are unavailable or the session was reentered.</exception>
	/// <exception cref="MemoryScanException">The context changed or CE supplied an invalid or oversized list.</exception>
	[MainThreadOnly]
	[RequiresPluginEnabled]
	public ImmutableArray<string> GetSavedResults()
	{
		ImmutableArray<string> names = WithScanner(ListOperation, MemoryScanState.ResultsReady,
			static (state, scanner) => ReadNames(state, scanner, ListOperation));
		return _unconfirmedResults is { Count: > 0 } ? names.RemoveAll(_unconfirmedResults.Contains) : names;
	}

	/// <summary>Checks a portable comparison name. CE can use names in its temporary scan files.</summary>
	/// <param name="name">One to 64 ASCII letters, digits, underscores or hyphens.</param>
	/// <returns>True for a valid name, including FIRST for comparison only. TMP and UNDO are reserved.</returns>
	public static bool IsValidResultName(string? name)
	{
		if (name is not { Length: > 0 and <= 64 } || name.Equals("TMP", StringComparison.OrdinalIgnoreCase) ||
			name.Equals("UNDO", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		foreach (char character in name)
		{
			if (!char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-'))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>Saves a completed scan and checks that CE lists and can reopen the comparison.</summary>
	/// <param name="name">A portable name accepted by <see cref="IsValidResultName" /> other than FIRST.</param>
	/// <param name="cancellationToken">Observed before the save. An accepted save cannot be interrupted.</param>
	/// <returns>True when confirmed, false for a duplicate name (case insensitive). No existing result is overwritten.</returns>
	/// <exception cref="ArgumentException">The name is invalid or reserved.</exception>
	/// <exception cref="MemoryScanStateException">The results are unavailable or the session was reentered.</exception>
	/// <exception cref="MemoryScanException">The context changed, CE failed or the save could not be confirmed.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled before the save.</exception>
	[MainThreadOnly]
	[RequiresPluginEnabled]
	public bool TrySaveResults(string name, CancellationToken cancellationToken = default)
	{
		if (!IsValidResultName(name) || name.Equals("FIRST", StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException("Choose a result name other than FIRST, TMP or UNDO.", nameof(name));
		}

		return WithScanner(SaveOperation, MemoryScanState.ResultsReady, (state, scanner) =>
		{
			cancellationToken.ThrowIfCancellationRequested();
			ImmutableArray<string> before = ReadNames(state, scanner, SaveOperation);
			if (_unconfirmedResults?.Contains(name) == true)
			{
				throw UnconfirmedResult();
			}

			if (before.Contains(name, StringComparer.OrdinalIgnoreCase))
			{
				return false;
			}

			if (before.Length >= MaximumNames || _unconfirmedResults?.Count >= MaximumNames)
			{
				throw InvalidDetail(SaveOperation);
			}

			EnsureDetailActive();
			EnsureCurrentContext(state, SaveOperation);
			EnsureDetailActive();
			cancellationToken.ThrowIfCancellationRequested();
			StringMarshaller.Push(state, name);
			_unconfirmedResults ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			_unconfirmedResults.Add(name);
			CheckCall(state, scanner.TryCallMethod(state, "saveCurrentResults"u8, 1, 0), SaveOperation);
			EnsureDetailActive();
			// A target switch after the write makes its outcome uncertain. Do not report the same refusal
			// as a context check before the write or ask a replacement target to confirm the old save.
			if (TryEnsureCurrentContext(state) != MemoryScanMaterializationStatus.Success)
			{
				throw new MemoryScanException(MemoryScanFailureKind.UnexpectedResult, SaveOperation,
					"The target or runtime changed after the save. The saved name could not be confirmed.");
			}

			ConfirmSavedResult(state, scanner, name);
			_unconfirmedResults.Remove(name);
			return true;
		});
	}

	private void ConfirmSavedResult(LuaState state, CEObject scanner, string name)
	{
		EnsureDetailActive();
		if (!ReadNames(state, scanner, SaveOperation).Contains(name, StringComparer.OrdinalIgnoreCase))
		{
			throw UnconfirmedResult();
		}

		// CE 7.7 LuaMemscan.pas creates a new TSavedScanHandler on each call. Its constructor opens
		// both comparison files. A failed open returns nil and an error. Release our handler immediately.
		EnsureDetailActive();
		StringMarshaller.Push(state, name);
		CheckCall(state, scanner.TryCallMethod(state, "getSavedResultHandler"u8, 1, 1), SaveOperation);
		if (!CEObject.TryRead(state, -1, out CEObject handler))
		{
			throw UnconfirmedResult();
		}

		CheckCall(state, handler.TryDestroy(state), SaveOperation);
		EnsureDetailActive();
		if (TryEnsureCurrentContext(state) != MemoryScanMaterializationStatus.Success)
		{
			throw UnconfirmedResult();
		}
	}

	private static MemoryScanException UnconfirmedResult() =>
		new(MemoryScanFailureKind.UnexpectedResult, SaveOperation,
			"Cheat Engine could not confirm a usable comparison. Choose a new name or reset the scan.");

	private T WithScanner<T>(string operation, MemoryScanState expected, Func<LuaState, CEObject, T> read)
	{
		RequireEnabledMainThread();
		RequireState(operation, expected);
		BeginSessionCall(operation);
		T result;
		try
		{
			using LuaRuntimeOperation runtime = LuaRuntime.AcquireOperation();
			LuaState state = runtime.State;
			using LuaFrame frame = new(state);
			EnsureCurrentContext(state, operation);
			EnsureDetailActive();
			result = read(state, _scanner!.Value.Handle);
		}
		finally
		{
			EndSessionCall();
		}

		ThrowIfReleasedDuringCall(operation);
		return result;
	}

	private void EnsureDetailActive()
	{
		ObjectDisposedException.ThrowIf(IsDisposalRequested, this);
	}

	private static ulong ReadCounter(LuaState state, ReadOnlySpan<byte> key)
	{
		using LuaFrame frame = new(state);
		CheckCall(state, state.TryGetField(-1, key), ProgressOperation);
		return ReadCount(state, ProgressOperation);
	}

	private static ulong ReadCount(LuaState state, string operation)
	{
		return state.TypeOf(-1) == LuaType.Number && Int64Marshaller.TryRead(state, -1, out long count) && count >= 0
			? (ulong) count
			: throw InvalidDetail(operation);
	}

	private bool PushSummaryProperty(LuaState state, CEObject scanner, ReadOnlySpan<byte> name)
	{
		EnsureDetailActive();
		CheckCall(state, scanner.TryGetProperty(state, name), SummaryOperation);
		return !state.IsNil(-1);
	}

	private static string ReadSummaryText(LuaState state, int maximumBytes, out bool truncated)
	{
		return state.TryReadUtf8(-1, out ReadOnlySpan<byte> bytes)
			? DecodeBoundedUtf8(bytes, maximumBytes, out truncated)
			: throw InvalidDetail(SummaryOperation);
	}

	private static ImmutableArray<string> ReadNames(LuaState state, CEObject scanner, string operation)
	{
		using LuaFrame frame = new(state);
		CheckCall(state, scanner.TryCallMethod(state, "getSavedResultList"u8, 0, 1), operation);
		if (!state.IsTable(-1) || state.RawLength(-1) > MaximumNames)
		{
			throw InvalidDetail(operation);
		}

		// Traverse actual entries so sparse or mixed tables cannot masquerade as an empty list.
		int table = state.Top;
		SortedDictionary<int, string> entries = [];
		state.PushNil();
		while (true)
		{
			CheckCall(state, state.TryNext(table, out bool more), operation);
			if (!more)
			{
				break;
			}

			if (entries.Count == MaximumNames || !state.IsInteger(-2) || !state.TryReadInteger(-2, out long key) ||
				key is < 0 or > MaximumNames || !state.TryReadUtf8(-1, out ReadOnlySpan<byte> name) ||
				name.Length is 0 or > 256)
			{
				throw InvalidDetail(operation);
			}

			entries.Add((int) key, Encoding.UTF8.GetString(name));
			state.Pop(1);
		}

		int expected = entries.ContainsKey(0) ? 0 : 1;
		ImmutableArray<string>.Builder names = ImmutableArray.CreateBuilder<string>(entries.Count);
		foreach ((int key, string name) in entries)
		{
			if (key != expected++)
			{
				throw InvalidDetail(operation);
			}

			names.Add(name);
		}

		return names.MoveToImmutable();
	}

	private static void CheckCall(LuaState state, LuaStatus status, string operation)
	{
		if (!status.IsOk)
		{
			ThrowLua(state, status, operation);
		}
	}

	private static MemoryScanException InvalidDetail(string operation)
	{
		return new MemoryScanException(MemoryScanFailureKind.UnexpectedResult, operation,
			"Cheat Engine returned invalid or unconfirmed scan details.");
	}
}
