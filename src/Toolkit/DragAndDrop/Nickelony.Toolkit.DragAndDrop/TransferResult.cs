namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>What a drop did, as the target reports it to its control and to the source of the drag.</summary>
public sealed record TransferResult
{
	private TransferResult(TransferOutcome outcome, TransferEffects effect, IReadOnlyList<object> newKeys, string? message, bool isReported = false)
	{
		Outcome = outcome;
		Effect = effect;
		NewKeys = newKeys;
		Message = message;
		IsReported = isReported;
	}

	/// <summary>How the transfer ended.</summary>
	public TransferOutcome Outcome { get; }

	/// <summary>What the transfer did to the items.</summary>
	/// <remarks>
	/// A source deletes nothing because of a <see cref="TransferEffects.Move"/> when <see cref="IsReported"/>
	/// is <see langword="true"/>.
	/// </remarks>
	public TransferEffects Effect { get; }

	/// <summary>The keys of the items that arrived, which the target selects.</summary>
	public IReadOnlyList<object> NewKeys { get; }

	/// <summary>What went wrong, or <see langword="null"/> when nothing did.</summary>
	public string? Message { get; }

	/// <summary>
	/// Whether the target is another application that the operating system reported, so only <see cref="Effect"/>
	/// is known and the source cannot tell whether the items arrived.
	/// </summary>
	public bool IsReported { get; }

	/// <summary>
	/// Creates the result of a drop on another application, of which only the effect that the operating system reported
	/// is known.
	/// </summary>
	/// <param name="effect">The effect the operating system reported.</param>
	public static TransferResult Reported(TransferEffects effect) =>
		new(outcome: TransferOutcome.Completed, effect, newKeys: [], message: null, isReported: true);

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

	/// <summary>Creates the result of a transfer that was canceled.</summary>
	public static TransferResult Canceled() => new(outcome: TransferOutcome.Canceled, effect: TransferEffects.None, newKeys: [], message: null);
}
