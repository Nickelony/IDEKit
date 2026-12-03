namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>Picks the one effect of a drop from the effects allowed and the keys held down.</summary>
public static class TransferEffectResolver
{
	/// <summary>Resolves the effect of a drop.</summary>
	/// <param name="allowed">The effects the source and the system allow.</param>
	/// <param name="modifiers">The modifier keys held down.</param>
	/// <param name="preferred">The effect the target prefers when no key says otherwise.</param>
	/// <param name="options">The keys that mean copy and link.</param>
	/// <returns>
	/// The link
	/// modifiers pick <see cref="TransferEffects.Link"/> and the copy modifier picks <see cref="TransferEffects.Copy"/>
	/// when the effect is allowed; otherwise, the preferred effect, otherwise, the first allowed effect of move,
	/// copy and link; <see cref="TransferEffects.None"/> when none is allowed.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	public static TransferEffects Resolve(TransferEffects allowed, InputModifiers modifiers, TransferEffects preferred, DragOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		if (
			options.LinkModifiers != InputModifiers.None
			&& (modifiers & options.LinkModifiers) == options.LinkModifiers
			&& allowed.HasFlag(TransferEffects.Link)
		)
		{
			return TransferEffects.Link;
		}

		if (
			options.CopyModifiers != InputModifiers.None
			&& (modifiers & options.CopyModifiers) == options.CopyModifiers
			&& allowed.HasFlag(TransferEffects.Copy)
		)
		{
			return TransferEffects.Copy;
		}

		if (preferred != TransferEffects.None && (allowed & preferred) == preferred)
			return preferred;

		foreach (TransferEffects candidate in new[] { TransferEffects.Move, TransferEffects.Copy, TransferEffects.Link })
		{
			if (allowed.HasFlag(candidate))
				return candidate;
		}

		return TransferEffects.None;
	}
}
