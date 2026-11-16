namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// The claims of a published snapshot, indexed by their chords under one layout, so the claims that a chord collides
/// with are found without a scan.
/// </summary>
/// <remarks>
/// The index belongs to one analysis and is never cached, because the next call may run under another layout.
/// A claim is found by the chord with each place replaced by the key the layout gives it, and each candidate
/// is confirmed with <see cref="LayoutPairingRules.ChordsPair"/>.
/// </remarks>
internal sealed class LayoutClaimIndex
{
	private readonly KeyLayout _layout;
	private readonly Dictionary<KeyChord, List<IndexedClaim>> _byNormalizedChord = [];
	private readonly List<IndexedClaim> _all = [];

	/// <param name="claims">The command that owns each claim.</param>
	/// <param name="layout">The layout under which chords pair.</param>
	internal LayoutClaimIndex(IEnumerable<KeyValuePair<ContextChord, string>> claims, KeyLayout layout)
	{
		_layout = layout;

		foreach ((ContextChord claim, string owner) in claims)
		{
			var indexed = new IndexedClaim(claim, owner);

			_all.Add(indexed);

			KeyChord normalized = LayoutPairingRules.Normalize(claim.Chord, layout);

			if (!_byNormalizedChord.TryGetValue(normalized, out List<IndexedClaim>? sameKey))
			{
				sameKey = [];
				_byNormalizedChord.Add(normalized, sameKey);
			}

			sameKey.Add(indexed);
		}
	}

	/// <summary>Every claim of the snapshot.</summary>
	internal IReadOnlyList<IndexedClaim> All => _all;

	/// <summary>
	/// The groups of claims whose chords name the same keys once each place is replaced by the key the layout gives it.
	/// </summary>
	/// <remarks>
	/// A group is a set of candidates: two of its claims may still name different places that the layout maps
	/// to one key.
	/// </remarks>
	internal IEnumerable<IReadOnlyList<IndexedClaim>> CandidateGroups => _byNormalizedChord.Values;

	/// <summary>Finds the claims whose chord pairs with a chord under the layout, whatever their context.</summary>
	/// <param name="chord">The chord to look up.</param>
	/// <returns>The claims that name the same keys as the chord, in the order the snapshot listed them.</returns>
	internal IEnumerable<IndexedClaim> FindPaired(KeyChord chord)
	{
		if (!_byNormalizedChord.TryGetValue(LayoutPairingRules.Normalize(chord, _layout), out List<IndexedClaim>? candidates))
			yield break;

		foreach (IndexedClaim candidate in candidates)
		{
			if (LayoutPairingRules.ChordsPair(chord, candidate.Claim.Chord, _layout))
				yield return candidate;
		}
	}

	/// <summary>
	/// Finds the claims that decide a chord in a context: those of the context
	/// when it has any, otherwise the always-active ones.
	/// </summary>
	/// <param name="chord">The chord to look up.</param>
	/// <param name="context">
	/// The context token of the proposal, or <see langword="null"/> for the always-active context.
	/// </param>
	/// <returns>
	/// The claims of the first tier that has one, and whether any context-scoped claim pairs with the chord.
	/// </returns>
	/// <remarks>
	/// A context claim shadows an always-active claim of the same chord, so the always-active claims count
	/// only when the context has none. An always-active proposal is active in every context, so a context-scoped claim
	/// competes with it, which the second value reports.
	/// </remarks>
	internal (IReadOnlyList<IndexedClaim> Hits, bool HasContextScopedClaim) FindCoActive(KeyChord chord, string? context)
	{
		List<IndexedClaim> contextHits = [];
		List<IndexedClaim> alwaysHits = [];

		bool hasContextScopedClaim = false;

		foreach (IndexedClaim paired in FindPaired(chord))
		{
			if (paired.Claim.Context is null)
				alwaysHits.Add(paired);
			else if (string.Equals(paired.Claim.Context, context, StringComparison.Ordinal))
				contextHits.Add(paired);

			hasContextScopedClaim |= paired.Claim.Context is not null;
		}

		return (contextHits.Count > 0 ? contextHits : alwaysHits, hasContextScopedClaim);
	}

	/// <summary>One claim of a snapshot and the command that owns it.</summary>
	/// <param name="Claim">The context and the chord that are claimed.</param>
	/// <param name="Owner">The id of the command that owns the claim.</param>
	internal readonly record struct IndexedClaim(ContextChord Claim, string Owner);
}
