namespace Nickelony.Toolkit.Undo;

/// <summary>Carries the result of one undo or redo that a tracker ran.</summary>
public sealed class RunCompletedEventArgs : EventArgs
{
	/// <summary>Creates the arguments for one undo or redo that a tracker ran.</summary>
	/// <param name="history">The history that the call named.</param>
	/// <param name="isRedo"><see langword="true"/> for a redo; <see langword="false"/> for an undo.</param>
	/// <param name="result">What the call did.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="history"/> or <paramref name="result"/> is <see langword="null"/>.
	/// </exception>
	public RunCompletedEventArgs(UndoHistory history, bool isRedo, UndoResult result)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentNullException.ThrowIfNull(result);

		History = history;
		IsRedo = isRedo;
		Result = result;
	}

	/// <summary>The history that the call named.</summary>
	public UndoHistory History { get; }

	/// <summary>Whether the call was a redo.</summary>
	public bool IsRedo { get; }

	/// <summary>What the call did, a refusal or a cancellation included.</summary>
	public UndoResult Result { get; }
}
