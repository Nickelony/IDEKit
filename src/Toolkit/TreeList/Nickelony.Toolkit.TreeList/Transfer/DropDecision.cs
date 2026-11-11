namespace Nickelony.Toolkit.TreeList;

/// <summary>The answer of a policy to an offer: the effect the drop would have, or the reason it is refused.</summary>
public sealed record DropDecision
{
	private DropDecision(TransferEffects effect, string? reason)
	{
		Effect = effect;
		Reason = reason;
	}

	/// <summary>Whether the drop is accepted.</summary>
	public bool IsAccepted => Effect != TransferEffects.None;

	/// <summary>The single effect the drop has; <see cref="TransferEffects.None"/> when it is refused.</summary>
	public TransferEffects Effect { get; }

	/// <summary>Why the drop is refused, or <see langword="null"/>.</summary>
	public string? Reason { get; }

	/// <summary>The text shown beside the pointer, such as "Copy 3 files to src", or <see langword="null"/>.</summary>
	public string? Hint { get; init; }

	/// <summary>Whether hovering the target for a moment should expand it, so the user can drop deeper.</summary>
	public bool ExpandsTarget { get; init; }

	/// <summary>Creates the decision of an accepted drop.</summary>
	/// <param name="effect">The one effect the drop has.</param>
	/// <exception cref="ArgumentException"><paramref name="effect"/> is <see cref="TransferEffects.None"/> or holds several flags.</exception>
	public static DropDecision Accept(TransferEffects effect)
	{
		if (effect is not (TransferEffects.Move or TransferEffects.Copy or TransferEffects.Link))
			throw new ArgumentException("An accepted drop has exactly one effect.", nameof(effect));

		return new DropDecision(effect, reason: null);
	}

	/// <summary>Creates the decision of a refused drop.</summary>
	/// <param name="reason">Why the drop is refused, or <see langword="null"/>.</param>
	public static DropDecision Reject(string? reason = null) => new(TransferEffects.None, reason);
}
