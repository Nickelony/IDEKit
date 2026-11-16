using Nickelony.Toolkit.KeyBindings.OverrideEntries;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Detects whether a proposed change to the bindings collides with the bindings that exist.</summary>
/// <remarks>
/// <see cref="Analyze(KeyBindingDescriptor, IReadOnlyList{KeyChord}, KeyBindingConflictPolicy, PublishedSnapshot, KeyLayout, out Dictionary{string, List{KeyChord}})"/>
/// judges a proposal against the published
/// maps under a keyboard layout, so a stroke by position collides with the stroke by character of the key the layout
/// gives its place. <see cref="FindLayoutCollisions"/> lists the published claims that the layout makes collide.
/// <see cref="CollidesWithPreservedEntry"/> judges a candidate state against the override entries whose commands
/// the catalog does not contain, which no map holds. The co-active claim and strict-prefix rules are owned
/// by <see cref="BindingClaimRules"/>.
/// </remarks>
internal sealed class KeyBindingConflictDetector
{
	private readonly KeyBindingCatalog _catalog;
	private readonly IReadOnlySet<string> _catalogCommandIds;
	private readonly KeyBindingOverrideCodec _overrideCodec;

	/// <param name="catalog">The catalog that supplies the descriptor of a command that owns a colliding chord.</param>
	/// <param name="catalogCommandIds">
	/// The ids of every cataloged command; an override entry outside this set is preserved.
	/// </param>
	/// <param name="overrideCodec">The codec that parses the bindings of a preserved entry.</param>
	internal KeyBindingConflictDetector(KeyBindingCatalog catalog, IReadOnlySet<string> catalogCommandIds, KeyBindingOverrideCodec overrideCodec)
	{
		_catalog = catalog;
		_catalogCommandIds = catalogCommandIds;
		_overrideCodec = overrideCodec;
	}

	/// <summary>Analyzes the proposed bindings against the published maps under a conflict policy.</summary>
	/// <param name="descriptor">The descriptor of the command the proposal applies to.</param>
	/// <param name="bindings">The proposed binding set.</param>
	/// <param name="conflictPolicy">The policy that controls how chords owned by other commands are treated.</param>
	/// <param name="published">The published maps to analyze against.</param>
	/// <param name="layout">The layout under which strokes by position and strokes by character pair.</param>
	/// <param name="conflictsByOwner">
	/// Receives the conflicting chords per command when the analysis succeeds, each as its owner spells it.
	/// </param>
	/// <returns>
	/// <see cref="KeyBindingOutcome.Succeeded"/> when the proposal
	/// passes the policy, <see cref="KeyBindingOutcome.PrefixConflict"/> for a strict prefix relationship,
	/// or <see cref="KeyBindingOutcome.Conflict"/> when the policy rejects an exact collision.
	/// </returns>
	/// <remarks>
	/// The policy is applied exactly as the service's apply path applies it, and a prefix
	/// relationship is reported before the exact conflicts and is never resolved by either policy.
	/// Only bindings co-active with the proposal compete; an always-active proposal competes with every context,
	/// including context-scoped bindings a lookup of the always-active context alone never reaches. One snapshot backs
	/// the whole analysis.
	/// </remarks>
	internal KeyBindingOutcome Analyze(
		KeyBindingDescriptor descriptor,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy,
		PublishedSnapshot published,
		KeyLayout layout,
		out Dictionary<string, List<KeyChord>> conflictsByOwner
	)
	{
		return Analyze(
			descriptor,
			bindings,
			conflictPolicy,
			published,
			layout,
			out conflictsByOwner,
			conflictingCommandId: out _,
			conflictingChord: out _
		);
	}

	/// <summary>
	/// Analyzes the proposed bindings and also names the command and the chord of an exact collision
	/// that the policy refuses.
	/// </summary>
	/// <param name="descriptor">The descriptor of the command the proposal applies to.</param>
	/// <param name="bindings">The proposed binding set.</param>
	/// <param name="conflictPolicy">The policy that controls how chords owned by other commands are treated.</param>
	/// <param name="published">The published maps to analyze against.</param>
	/// <param name="layout">The layout under which strokes by position and strokes by character pair.</param>
	/// <param name="conflictsByOwner">
	/// Receives the conflicting chords per command when the analysis succeeds, each as its owner spells it.
	/// </param>
	/// <param name="conflictingCommandId">
	/// The command that owns the refused chord, or <see langword="null"/> for any other outcome
	/// and when no command owns it, as with a context-scoped claim that an always-active proposal collides with.
	/// </param>
	/// <param name="conflictingChord">
	/// The refused chord, or <see langword="null"/> when <paramref name="conflictingCommandId"/> is.
	/// </param>
	internal KeyBindingOutcome Analyze(
		KeyBindingDescriptor descriptor,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy,
		PublishedSnapshot published,
		KeyLayout layout,
		out Dictionary<string, List<KeyChord>> conflictsByOwner,
		out string? conflictingCommandId,
		out KeyChord? conflictingChord
	)
	{
		conflictsByOwner = new Dictionary<string, List<KeyChord>>(StringComparer.Ordinal);
		conflictingCommandId = null;
		conflictingChord = null;

		string? context = descriptor.Context;
		var claims = new LayoutClaimIndex(published.CommandsByChord, layout);

		// A prefix relationship is a declaration error rather than a competing claim: the shorter chord
		// always resolves first, so the longer one could never dispatch. It is reported before the exact
		// conflicts so that Replace cannot silently accept a set that leaves one of its chords unreachable.
		foreach (KeyChord binding in bindings)
		{
			if (
				BindingClaimRules.HasPrefixRelationship(claims, chord: binding, command: descriptor.CommandId, context, layout)
				|| IsPrefixOfAnotherInSet(bindings, binding, layout)
			)
			{
				return KeyBindingOutcome.PrefixConflict;
			}
		}

		foreach (KeyChord binding in bindings)
		{
			(IReadOnlyList<LayoutClaimIndex.IndexedClaim> hits, bool hasContextScopedClaim) = claims.FindCoActive(binding, context);
			bool collidesWithAnotherCommand = false;

			foreach (LayoutClaimIndex.IndexedClaim hit in hits)
			{
				if (string.Equals(hit.Owner, descriptor.CommandId, StringComparison.Ordinal))
					continue;

				collidesWithAnotherCommand = true;

				if (
					conflictPolicy == KeyBindingConflictPolicy.Reject
					|| !_catalog.TryGetDescriptor(hit.Owner, out KeyBindingDescriptor? ownerDescriptor)
					|| ownerDescriptor.RemappingPolicy != KeyBindingRemappingPolicy.Remappable
				)
				{
					conflictingCommandId = hit.Owner;
					conflictingChord = binding;

					return KeyBindingOutcome.Conflict;
				}

				if (!conflictsByOwner.TryGetValue(hit.Owner, out List<KeyChord>? ownerConflicts))
				{
					ownerConflicts = [];
					conflictsByOwner.Add(hit.Owner, ownerConflicts);
				}

				if (!ownerConflicts.Contains(hit.Claim.Chord))
					ownerConflicts.Add(hit.Claim.Chord);
			}

			// A lookup of the always-active context alone never reaches a context-scoped binding, but an
			// always-active proposal is active in every context, so a context-scoped claim still
			// competes with it.
			if (!collidesWithAnotherCommand && context is null && hasContextScopedClaim)
				return KeyBindingOutcome.Conflict;
		}

		return KeyBindingOutcome.Succeeded;
	}

	/// <summary>
	/// Finds the pairs of published claims of two commands that collide under a layout although each is legal
	/// as it is spelled.
	/// </summary>
	/// <param name="published">The published maps to read.</param>
	/// <param name="layout">The layout under which strokes by position and strokes by character pair.</param>
	/// <returns>
	/// One collision for each pair of co-active claims of two commands whose chords pair up stroke for stroke
	/// under the layout, with the command ids in ordinal order and the collisions in the order of their ids and chords.
	/// </returns>
	/// <remarks>
	/// A pair of claims that spell one chord cannot both be co-active in a published snapshot, so each result
	/// pairs a stroke by position with a stroke by character, or two places that the layout maps to different keys
	/// than the claims were written under.
	/// </remarks>
	internal static IReadOnlyList<KeyBindingLayoutCollision> FindLayoutCollisions(PublishedSnapshot published, KeyLayout layout)
	{
		var claims = new LayoutClaimIndex(published.CommandsByChord, layout);
		var collisions = new List<KeyBindingLayoutCollision>();

		foreach (IReadOnlyList<LayoutClaimIndex.IndexedClaim> group in claims.CandidateGroups)
		{
			for (int first = 0; first < group.Count; first++)
			{
				for (int second = first + 1; second < group.Count; second++)
				{
					LayoutClaimIndex.IndexedClaim left = group[first];
					LayoutClaimIndex.IndexedClaim right = group[second];

					if (
						!string.Equals(left.Owner, right.Owner, StringComparison.Ordinal)
						&& left.Claim.IsCoActiveWith(right.Claim)
						&& LayoutPairingRules.ChordsPair(left.Claim.Chord, right.Claim.Chord, layout)
					)
					{
						collisions.Add(CreateCollision(left, right));
					}
				}
			}
		}

		collisions.Sort(CompareCollisions);

		return collisions;
	}

	/// <summary>
	/// Determines whether a candidate introduces a claim that collides with a preserved override entry:
	/// one whose command id the catalog does not contain.
	/// </summary>
	/// <param name="candidate">The runtime maps of the candidate state.</param>
	/// <param name="appliedOverrides">The override state currently applied.</param>
	/// <param name="currentPublished">The runtime maps currently published.</param>
	/// <returns>
	/// <see langword="true"/> when a newly introduced claim collides
	/// with a preserved entry; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// A preserved entry is not in the runtime maps, but a later run may catalog its command, so a colliding
	/// claim (the same chord, or a strict prefix relationship in either direction) is refused. Only claims the current
	/// state does not already hold are compared, and preserved strokes are parsed without logging.
	/// The comparison reads no layout, as the map build does, so the same document is accepted under every layout.
	/// </remarks>
	internal bool CollidesWithPreservedEntry(PublishedSnapshot candidate, KeyBindingOverrides appliedOverrides, PublishedSnapshot currentPublished)
	{
		foreach (KeyBindingOverrideEntry entry in appliedOverrides.Entries)
		{
			if (_catalogCommandIds.Contains(entry.CommandId))
				continue;

			foreach (KeyBindingOverrideChord binding in entry.Bindings)
			{
				if (_overrideCodec.ParseBinding(binding, entry.CommandId, logDiagnostics: false) is not KeyChord preserved)
					continue;

				foreach (ContextChord claim in candidate.CommandsByChord.Keys)
				{
					if (currentPublished.CommandsByChord.ContainsKey(claim))
						continue;

					if (
						preserved == claim.Chord
						|| BindingClaimRules.IsStrictPrefix(preserved, claim.Chord)
						|| BindingClaimRules.IsStrictPrefix(claim.Chord, preserved)
					)
					{
						return true;
					}
				}
			}
		}

		return false;
	}

	/// <summary>
	/// Determines whether a chord in a proposed set is a strict prefix of another chord in the same set,
	/// under a layout.
	/// </summary>
	private static bool IsPrefixOfAnotherInSet(IReadOnlyList<KeyChord> bindings, KeyChord chord, KeyLayout layout)
	{
		foreach (KeyChord candidate in bindings)
		{
			if (LayoutPairingRules.IsStrictPrefixOf(chord, candidate, layout))
				return true;
		}

		return false;
	}

	private static KeyBindingLayoutCollision CreateCollision(LayoutClaimIndex.IndexedClaim left, LayoutClaimIndex.IndexedClaim right)
	{
		return string.CompareOrdinal(left.Owner, right.Owner) <= 0
			? new KeyBindingLayoutCollision(
				FirstCommandId: left.Owner,
				FirstChord: left.Claim.Chord,
				SecondCommandId: right.Owner,
				SecondChord: right.Claim.Chord
			)
			: new KeyBindingLayoutCollision(
				FirstCommandId: right.Owner,
				FirstChord: right.Claim.Chord,
				SecondCommandId: left.Owner,
				SecondChord: left.Claim.Chord
			);
	}

	private static int CompareCollisions(KeyBindingLayoutCollision left, KeyBindingLayoutCollision right)
	{
		int byFirst = string.CompareOrdinal(left.FirstCommandId, right.FirstCommandId);

		if (byFirst != 0)
			return byFirst;

		int bySecond = string.CompareOrdinal(left.SecondCommandId, right.SecondCommandId);

		return bySecond != 0
			? bySecond
			: string.CompareOrdinal(left.FirstChord.ToString() + left.SecondChord, right.FirstChord.ToString() + right.SecondChord);
	}
}
