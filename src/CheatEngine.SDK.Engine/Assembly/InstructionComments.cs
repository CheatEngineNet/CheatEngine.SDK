using System;
using System.Text;
using System.Text.Unicode;

using CheatEngine.SDK.Annotations.Lifetime;
using CheatEngine.SDK.Engine.Values;
using CheatEngine.SDK.Lua.Calls;
using CheatEngine.SDK.Lua.CompilerServices;
using CheatEngine.SDK.Lua.References;
using CheatEngine.SDK.Lua.Runtime;
using CheatEngine.SDK.Lua.State;

namespace CheatEngine.SDK.Engine.Assembly;

/// <summary>Reads and edits the user comments displayed by Cheat Engine's disassembler.</summary>
/// <remarks>
///     Comments belong to Cheat Engine's shared view. They can outlive the plugin and changing them does not write
///     target memory. We check the selected PID before and after each call. A switch detected after an edit
///     leaves the effect uncertain. No rollback is attempted because another editor may have changed the same comment.
/// </remarks>
public static class InstructionComments
{
	/// <summary>Maximum UTF-8 byte length of a comment copied to or from Cheat Engine.</summary>
	public const int MaximumUtf8Bytes = 65_536;

	private static readonly LuaRef SGetComment = new();
	private static readonly LuaRef SSetComment = new();
	private static readonly UTF8Encoding SStrictUtf8 = new(false, true);

	/// <summary>Gets the user comment for a profiled address, without truncating the text.</summary>
	/// <param name="targetProfile">A profile obtained from <see cref="InstructionProfiles.TryObserveCurrent" />.</param>
	/// <param name="address">The address shown in the disassembler.</param>
	/// <param name="maximumUtf8Bytes">Decode limit from zero to <see cref="MaximumUtf8Bytes" />.</param>
	/// <param name="comment">The copied text, or the empty string on absence or failure.</param>
	/// <param name="requiredUtf8Bytes">
	///     Encoded size on success or <see cref="InstructionOperationStatus.OutputTooLong" />, otherwise zero.
	/// </param>
	/// <returns>The operation status. An empty string or Lua <c>nil</c> represents an absent comment.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The requested limit is outside the supported range.</exception>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InstructionOperationStatus TryGet(InstructionTargetProfile targetProfile, Address address,
		int maximumUtf8Bytes, out string comment, out int requiredUtf8Bytes)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(maximumUtf8Bytes);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumUtf8Bytes, MaximumUtf8Bytes);
		comment = string.Empty;
		requiredUtf8Bytes = 0;
		InstructionOperationStatus status = targetProfile.Validate(address);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		status = Call(state, targetProfile, address, null, out _);
		if (status != InstructionOperationStatus.Success || state.IsNil(-1))
		{
			return status;
		}

		if (state.TypeOf(-1) != LuaType.String || state.RawLength(-1) > int.MaxValue)
		{
			return InstructionOperationStatus.InvalidResult;
		}

		if (!state.TryReadUtf8(-1, out ReadOnlySpan<byte> text))
		{
			return InstructionOperationStatus.InvalidResult;
		}

		if (text.Length > maximumUtf8Bytes)
		{
			requiredUtf8Bytes = text.Length;
			return InstructionOperationStatus.OutputTooLong;
		}

		if (text.Contains((byte) 0) || !Utf8.IsValid(text))
		{
			return InstructionOperationStatus.InvalidResult;
		}

		comment = Encoding.UTF8.GetString(text);
		requiredUtf8Bytes = text.Length;
		return InstructionOperationStatus.Success;
	}

	/// <summary>Replaces a user comment, passing its text as a Lua string argument.</summary>
	/// <param name="targetProfile">The selected instruction profile.</param>
	/// <param name="address">The address to annotate.</param>
	/// <param name="comment">Valid Unicode text without embedded NUL. Empty text removes the comment.</param>
	/// <param name="callAttempted">True if the setter was attempted. A failed attempt can still change CE.</param>
	/// <returns>Success means the protected setter returned normally and the selected PID still matched.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="comment" /> is null.</exception>
	/// <exception cref="ArgumentException">Text contains NUL, malformed UTF-16 or too many UTF-8 bytes.</exception>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InstructionOperationStatus TrySet(InstructionTargetProfile targetProfile, Address address,
		string comment, out bool callAttempted)
	{
		ArgumentNullException.ThrowIfNull(comment);
		callAttempted = false;
		if (comment.Length > MaximumUtf8Bytes || comment.Contains('\0') ||
			SStrictUtf8.GetByteCount(comment) > MaximumUtf8Bytes)
		{
			throw new ArgumentException("A comment must fit in 65536 UTF-8 bytes and contain no NUL.", nameof(comment));
		}

		InstructionOperationStatus status = targetProfile.Validate(address);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		using LuaRuntimeOperation operation = LuaRuntime.AcquireOperation();
		LuaState state = operation.State;
		using LuaFrame frame = new(state);
		return Call(state, targetProfile, address, comment, out callAttempted);
	}

	/// <summary>Clears the comment at the given address by setting it to the empty string.</summary>
	/// <param name="targetProfile">The selected instruction profile.</param>
	/// <param name="address">The address whose annotation to clear.</param>
	/// <param name="callAttempted">True if the setter was attempted. A failed attempt can still change CE.</param>
	/// <returns>The same outcome as <see cref="TrySet" /> with empty text.</returns>
	/// <exception cref="InvalidOperationException">The plugin is disabled or this thread has no Lua state.</exception>
	[RequiresPluginEnabled]
	public static InstructionOperationStatus TryClear(InstructionTargetProfile targetProfile, Address address,
		out bool callAttempted)
	{
		return TrySet(targetProfile, address, string.Empty, out callAttempted);
	}

	private static InstructionOperationStatus Call(LuaState state, InstructionTargetProfile targetProfile,
		Address address, string? replacement, out bool callAttempted)
	{
		callAttempted = false;
		InstructionOperationStatus status = InstructionProfiles.TryVerifyCurrent(state, targetProfile.Target);
		if (status != InstructionOperationStatus.Success)
		{
			return status;
		}

		int top = state.Top;
		try
		{
			LuaGlobalPushStatus global = replacement is null
				? LuaGlobalFunctions.TryPushWithStatus(state, SGetComment, "getComment"u8)
				: LuaGlobalFunctions.TryPushWithStatus(state, SSetComment, "setComment"u8);
			if (global != LuaGlobalPushStatus.Success)
			{
				return global == LuaGlobalPushStatus.Unavailable
					? InstructionOperationStatus.GlobalUnavailable
					: InstructionOperationStatus.LuaFailure;
			}

			// A global lookup can run a Lua __index handler. Refuse an observed switch before making an edit.
			if (replacement is not null)
			{
				status = InstructionProfiles.TryVerifyCurrent(state, targetProfile.Target);
				if (status != InstructionOperationStatus.Success)
				{
					return status;
				}
			}

			Address.Push(state, address);
			if (replacement is not null)
			{
				state.PushString(replacement);
			}

			callAttempted = true;
			if (!state.TryCall(replacement is null ? 1 : 2, LuaState.MultipleResults).IsOk)
			{
				return InstructionOperationStatus.LuaFailure;
			}

			status = InstructionProfiles.TryVerifyCurrent(state, targetProfile.Target);
			int expected = replacement is null ? 1 : 0;
			return status == InstructionOperationStatus.Success && state.Top - top != expected
				? InstructionOperationStatus.InvalidResult
				: status;
		}
		catch (LuaException)
		{
			return InstructionOperationStatus.LuaFailure;
		}
	}
}
