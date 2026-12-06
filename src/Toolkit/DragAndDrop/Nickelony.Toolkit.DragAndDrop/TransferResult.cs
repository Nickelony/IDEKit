namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>What a drop did, as the target reports it to its control and to the source of the drag.</summary>
public sealed record TransferResult
{
	private TransferResult(
		TransferOutcome outcome,
		TransferEffects effect,
		IReadOnlyList<object> newKeys,
		string? message,
		Exception? exception = null
	)
	{
		Outcome = outcome;
		Effect = effect;
		NewKeys = newKeys;
		Message = message;
		Exception = exception;
	}

	/// <summary>How the transfer ended.</summary>
	public TransferOutcome Outcome { get; }

	/// <summary>What the transfer did to the items.</summary>
	/// <remarks>
	/// For <see cref="TransferOutcome.Reported"/> it is the effect that the operating system reported, which is all that
	/// is known.
	/// </remarks>
	public TransferEffects Effect { get; }

	/// <summary>The keys of the items that arrived, which the target selects.</summary>
	public IReadOnlyList<object> NewKeys { get; }

	/// <summary>What went wrong, or <see langword="null"/> when nothing did.</summary>
	public string? Message { get; }

	/// <summary>
	/// The exception that ended the transfer, or <see langword="null"/> when it did not end on one.
	/// </summary>
	/// <remarks>
	/// <see cref="Message"/> carries its message. The property is set by <see cref="Failed(string, Exception)"/>,
	/// which the drop target coordinator uses for an exception that a policy throws.
	/// </remarks>
	public Exception? Exception { get; }

	/// <summary>
	/// Creates the result of a drop on another application, of which only the effect that the operating system reported
	/// is known, so the source cannot tell whether the items arrived.
	/// </summary>
	/// <param name="effect">The effect the operating system reported.</param>
	public static TransferResult Reported(TransferEffects effect) =>
		new(outcome: TransferOutcome.Reported, effect, newKeys: [], message: null);

	/// <summary>Creates the result of a transfer that moved every item.</summary>
	/// <param name="effect">What the transfer did.</param>
	/// <param name="newKeys">The keys of the arrived items.</param>
	public static TransferResult Completed(TransferEffects effect, IReadOnlyList<object> newKeys)
	{
		ArgumentNullException.ThrowIfNull(newKeys);
		return new TransferResult(outcome: TransferOutcome.Completed, effect, newKeys, message: null);
	}

	/// <summary>Creates the result of a transfer that moved some of the items.</summary>
	/// <param name="effect">What the transfer did.</param>
	/// <param name="newKeys">The keys of the arrived items.</param>
	/// <param name="message">What went wrong.</param>
	public static TransferResult Partial(TransferEffects effect, IReadOnlyList<object> newKeys, string message)
	{
		ArgumentNullException.ThrowIfNull(newKeys);
		ArgumentNullException.ThrowIfNull(message);

		return new TransferResult(outcome: TransferOutcome.Partial, effect, newKeys, message);
	}

	/// <summary>Creates the result of a transfer that failed.</summary>
	/// <param name="message">What went wrong.</param>
	public static TransferResult Failed(string message)
	{
		ArgumentNullException.ThrowIfNull(message);
		return new TransferResult(outcome: TransferOutcome.Failed, effect: TransferEffects.None, newKeys: [], message);
	}

	/// <summary>Creates the result of a transfer that failed on an exception.</summary>
	/// <param name="message">What went wrong.</param>
	/// <param name="exception">The exception that ended the transfer.</param>
	public static TransferResult Failed(string message, Exception exception)
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(exception);

		return new TransferResult(
			outcome: TransferOutcome.Failed,
			effect: TransferEffects.None,
			newKeys: [],
			message,
			exception
		);
	}

	/// <summary>
	/// Creates the result of a transfer that did not happen and failed nowhere: it was canceled, or the target refused
	/// it or had nothing to move.
	/// </summary>
	public static TransferResult Canceled() => new(outcome: TransferOutcome.Canceled, effect: TransferEffects.None, newKeys: [], message: null);
}
