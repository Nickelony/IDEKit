namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// The answer of a policy to a request: the effect the drop would have, the reason it is refused, or an answer
/// still to come.
/// </summary>
public sealed record DropDecision
{
	private DropDecision(TransferEffects effect, string? reason, Func<CancellationToken, Task<DropDecision>>? resolveAsync = null)
	{
		Effect = effect;
		Reason = reason;
		ResolveAsync = resolveAsync;
	}

	/// <summary>Whether the drop is accepted.</summary>
	public bool IsAccepted => Effect != TransferEffects.None;

	/// <summary>Whether the answer is still to come, so the drop is refused until it arrives.</summary>
	public bool IsPending => ResolveAsync is not null;

	/// <summary>The work that produces the final answer of a pending decision.</summary>
	internal Func<CancellationToken, Task<DropDecision>>? ResolveAsync { get; }

	/// <summary>The single effect the drop has; <see cref="TransferEffects.None"/> when it is refused.</summary>
	public TransferEffects Effect { get; }

	/// <summary>Why the drop is refused, or <see langword="null"/>.</summary>
	public string? Reason { get; }

	/// <summary>The text shown beside the pointer, such as "Copy 3 files to src", or <see langword="null"/>.</summary>
	public string? Hint { get; init; }

	/// <summary>Whether hovering the target for a moment should expand it, so the user can drop deeper.</summary>
	public bool ExpandTarget { get; init; }

	/// <summary>Creates the decision of an accepted drop.</summary>
	/// <param name="effect">The one effect the drop has.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="effect"/> is <see cref="TransferEffects.None"/> or holds several flags.
	/// </exception>
	public static DropDecision Accept(TransferEffects effect)
	{
		if (effect is not (TransferEffects.Move or TransferEffects.Copy or TransferEffects.Link))
			throw new ArgumentException("An accepted drop has exactly one effect.", nameof(effect));

		return new DropDecision(effect, reason: null);
	}

	/// <summary>Creates the decision of a refused drop.</summary>
	/// <param name="reason">Why the drop is refused, or <see langword="null"/>.</param>
	public static DropDecision Reject(string? reason = null) => new(TransferEffects.None, reason);

	/// <summary>
	/// Creates the decision of a policy that needs time to answer, such as one that reads a file before it accepts.
	/// </summary>
	/// <param name="resolveAsync">
	/// Produces the final answer, which is never pending. The target calls it once for the position
	/// under the pointer, passes a token that is canceled when the pointer leaves the position, and shows the answer
	/// only while the pointer is there.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="resolveAsync"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A pending decision refuses the drop and shows <see cref="Hint"/>, which a <c>with</c> expression sets.
	/// The system learns the effect at the first pointer move after the answer arrived, and a drop
	/// before then is refused.
	/// </remarks>
	public static DropDecision Defer(Func<CancellationToken, Task<DropDecision>> resolveAsync)
	{
		ArgumentNullException.ThrowIfNull(resolveAsync);
		return new DropDecision(TransferEffects.None, reason: null, resolveAsync);
	}
}
