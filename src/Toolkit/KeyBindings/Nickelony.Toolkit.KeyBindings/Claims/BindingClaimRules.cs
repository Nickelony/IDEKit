using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>The conflict rules that a set of chord claims must satisfy.</summary>
/// <remarks>
/// A chord may not be claimed by two commands whose contexts can be active at the same time, and a claimed chord
/// may not be a strict prefix of another co-active claimed chord. The catalog's default-claim validation, a map build
/// (including the catalog default an override shadows), and a mutation's candidate analysis all evaluate the same rules
/// through this type.
/// </remarks>
internal static class BindingClaimRules
{
	/// <summary>
	/// Finds the collected claim that is co-active with a candidate claim: the claim of the same context,
	/// the always-active claim, or, for an always-active candidate, a context-scoped claim.
	/// </summary>
	/// <param name="claims">The claims collected so far.</param>
	/// <param name="candidate">The claim under test, carrying its context token and chord.</param>
	/// <param name="conflictingClaim">
	/// Receives the co-active claim when the method returns <see langword="true"/>.
	/// </param>
	/// <param name="conflictingOwner">
	/// Receives the id of the command that owns the co-active claim when the method returns <see langword="true"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when a co-active claim already exists; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The owner is returned so a map build can describe the shadowed catalog default.
	/// </remarks>
	internal static bool TryGetCoActiveClaim(
		ClaimSet claims,
		ContextChord candidate,
		out ContextChord conflictingClaim,
		[NotNullWhen(true)] out string? conflictingOwner
	)
	{
		var alwaysClaim = new ContextChord(ContextChord.Always, candidate.Chord);

		if (claims.TryGetOwner(alwaysClaim, out string? alwaysOwner))
		{
			conflictingClaim = alwaysClaim;
			conflictingOwner = alwaysOwner;

			return true;
		}

		// A context-scoped candidate can conflict only with the always-active claim (probed above) or a
		// claim of its own token; scopedClaim equals alwaysClaim for an always-active candidate, so it is
		// probed only when the candidate carries a token.
		if (candidate.Context is not null)
		{
			var scopedClaim = new ContextChord(candidate.Context, candidate.Chord);

			if (claims.TryGetOwner(scopedClaim, out string? scopedOwner))
			{
				conflictingClaim = scopedClaim;
				conflictingOwner = scopedOwner;

				return true;
			}

			conflictingClaim = default;
			conflictingOwner = default;

			return false;
		}

		if (claims.TryGetScopedClaim(candidate.Chord, out ContextChord scopedClaimOfChord))
		{
			conflictingClaim = scopedClaimOfChord;
			conflictingOwner = claims.Owners[scopedClaimOfChord];

			return true;
		}

		conflictingClaim = default;
		conflictingOwner = default;

		return false;
	}

	/// <summary>
	/// Determines whether a strict prefix of a claim is already claimed co-actively, which would make the claim
	/// unreachable because the shorter chord always resolves first.
	/// </summary>
	/// <param name="claims">The claims collected so far.</param>
	/// <param name="contextScopedChords">The chords that have a context-scoped claim.</param>
	/// <param name="claim">The claim whose prefix is tested.</param>
	/// <param name="prefix">A strict prefix of <paramref name="claim"/>'s chord.</param>
	/// <returns>
	/// <see langword="true"/> when the prefix is claimed in a co-active context; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// A prefix claimed in a different context leaves both chords reachable and is not a conflict.
	/// </remarks>
	internal static bool IsPrefixConflict(
		IReadOnlyDictionary<ContextChord, string> claims,
		IReadOnlySet<KeyChord> contextScopedChords,
		ContextChord claim,
		KeyChord prefix
	) => TryGetPrefixClaim(claims, contextScopedChords, claim, prefix, prefixClaim: out _);

	/// <summary>
	/// Finds the claim that holds a strict prefix of a claim in a co-active context, so a message can name its owner.
	/// </summary>
	/// <param name="claims">The claims collected so far, with the command that owns each.</param>
	/// <param name="contextScopedChords">The chords that have a context-scoped claim.</param>
	/// <param name="claim">The claim whose prefix is tested.</param>
	/// <param name="prefix">A strict prefix of <paramref name="claim"/>'s chord.</param>
	/// <param name="prefixClaim">
	/// Receives the claim of the prefix when the method returns <see langword="true"/>: the one of the context of
	/// <paramref name="claim"/>, then the always-active one, then, for an always-active claim, the first context-scoped one.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the prefix is claimed in a co-active context; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// <see cref="IsPrefixConflict"/> answers through this method, so the answer and the claim it names cannot disagree.
	/// </remarks>
	internal static bool TryGetPrefixClaim(
		IReadOnlyDictionary<ContextChord, string> claims,
		IReadOnlySet<KeyChord> contextScopedChords,
		ContextChord claim,
		KeyChord prefix,
		out ContextChord prefixClaim
	)
	{
		var sameContext = new ContextChord(claim.Context, prefix);

		if (claims.ContainsKey(sameContext))
		{
			prefixClaim = sameContext;
			return true;
		}

		var always = new ContextChord(ContextChord.Always, prefix);

		if (claims.ContainsKey(always))
		{
			prefixClaim = always;
			return true;
		}

		if (claim.Context is null && contextScopedChords.Contains(prefix))
		{
			prefixClaim = claims.Keys.FirstOrDefault(key => key.Context is not null && key.Chord.Equals(prefix));
			return true;
		}

		prefixClaim = default;
		return false;
	}

	/// <summary>
	/// Determines whether a proposed chord has a strict prefix relationship with a bound chord of another command,
	/// in either direction, within a context, under a keyboard layout.
	/// </summary>
	/// <param name="claims">The claims of the published snapshot, indexed under <paramref name="layout"/>.</param>
	/// <param name="chord">The proposed chord.</param>
	/// <param name="command">The id of the command the proposal applies to.</param>
	/// <param name="context">
	/// The context token the proposal would use, or <see langword="null"/> for the always-active context.
	/// </param>
	/// <param name="layout">The layout under which strokes by position and strokes by character pair.</param>
	/// <returns>
	/// <see langword="true"/> when a co-active prefix relationship exists; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// Chords the command already owns are ignored: the proposal replaces its whole stored set.
	/// Only co-active contexts compete, so a prefix relationship with a chord in a different context leaves
	/// both chords reachable.
	/// </remarks>
	internal static bool HasPrefixRelationship(LayoutClaimIndex claims, KeyChord chord, string command, string? context, KeyLayout layout)
	{
		var proposed = new ContextChord(context, chord);

		// The proposal is a strict prefix of a longer bound chord: the proposal resolves first, so the
		// longer chord could never dispatch.
		foreach (LayoutClaimIndex.IndexedClaim bound in claims.All)
		{
			if (
				!string.Equals(bound.Owner, command, StringComparison.Ordinal)
				&& proposed.IsCoActiveWith(bound.Claim)
				&& LayoutPairingRules.IsStrictPrefixOf(chord, bound.Claim.Chord, layout)
			)
			{
				return true;
			}
		}

		// A bound chord is a strict prefix of the proposal: the bound chord resolves first, so the
		// proposal could never dispatch.
		foreach (KeyChord prefix in GetStrictPrefixes(chord))
		{
			if (IsChordClaimedByCoActiveBinding(claims, chord: prefix, context, command))
				return true;
		}

		return false;
	}

	/// <summary>
	/// Resolves the command a chord dispatches to in a context: the context's own binding first,
	/// then the always-active binding.
	/// </summary>
	/// <param name="commandsByChord">The id of the command a context-and-chord resolves to.</param>
	/// <param name="chord">The chord to resolve.</param>
	/// <param name="context">The active context token, or <see langword="null"/> for the always-active context.</param>
	/// <param name="owner">
	/// Receives the id of the command the chord dispatches to when the method returns <see langword="true"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the chord is claimed in a co-active context; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// Only the requested context and the always-active context can be active at the same time,
	/// so those are the only buckets a lookup considers. A published snapshot resolves a chord through this method,
	/// so a dispatch and a conflict analysis agree on the lookup.
	/// </remarks>
	internal static bool TryGetOwner(
		IReadOnlyDictionary<ContextChord, string> commandsByChord,
		KeyChord chord,
		string? context,
		[NotNullWhen(true)] out string? owner
	)
	{
		// With no active token the two probes are the same key, so the dictionary is probed once.
		if (context is null)
			return commandsByChord.TryGetValue(new ContextChord(ContextChord.Always, chord), out owner);

		return commandsByChord.TryGetValue(new ContextChord(context, chord), out owner)
			|| commandsByChord.TryGetValue(new ContextChord(ContextChord.Always, chord), out owner);
	}

	/// <summary>Enumerates the strict prefixes of a chord, from its first stroke up to all but its last.</summary>
	/// <param name="chord">The chord whose prefixes are enumerated.</param>
	/// <returns>The strict prefixes, shortest first; empty when the chord has one stroke.</returns>
	/// <remarks>
	/// Every scan of a chord against the prefixes of the other chords goes through this method, so the catalog,
	/// the map build, and the candidate analysis cannot disagree about what a prefix is.
	/// </remarks>
	internal static IEnumerable<KeyChord> GetStrictPrefixes(KeyChord chord)
	{
		for (int length = 1; length < chord.StrokeCount; length++)
			yield return new KeyChord(chord.Strokes[..length]);
	}

	/// <summary>
	/// Determines whether <paramref name="prefix"/> is a strict prefix of <paramref name="chord"/>,
	/// that is whether the strokes of <paramref name="prefix"/> match the leading strokes of <paramref name="chord"/>
	/// and the latter has more strokes.
	/// </summary>
	/// <param name="prefix">The candidate prefix.</param>
	/// <param name="chord">The chord the prefix is tested against.</param>
	/// <returns>
	/// <see langword="true"/> when <paramref name="prefix"/> is a strict
	/// prefix of <paramref name="chord"/>; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool IsStrictPrefix(KeyChord prefix, KeyChord chord)
	{
		if (prefix.StrokeCount >= chord.StrokeCount)
			return false;

		ReadOnlySpan<KeyStroke> prefixStrokes = prefix.Strokes;
		ReadOnlySpan<KeyStroke> chordStrokes = chord.Strokes;

		for (int index = 0; index < prefixStrokes.Length; index++)
		{
			if (prefixStrokes[index] != chordStrokes[index])
				return false;
		}

		return true;
	}

	/// <summary>
	/// Determines whether another command claims the chord, or a chord that pairs with it, in a context
	/// that is co-active with the given context.
	/// </summary>
	/// <remarks>
	/// An always-active proposal collides with any context-scoped claim of the chord without an owner check:
	/// a command's bindings all live in its single context, so a context-scoped claim never belongs to the command
	/// that proposes an always-active binding.
	/// </remarks>
	private static bool IsChordClaimedByCoActiveBinding(LayoutClaimIndex claims, KeyChord chord, string? context, string command)
	{
		(IReadOnlyList<LayoutClaimIndex.IndexedClaim> hits, bool hasContextScopedClaim) = claims.FindCoActive(chord, context);

		if (hits.Count > 0)
			return hits.Any(hit => !string.Equals(hit.Owner, command, StringComparison.Ordinal));

		return context is null && hasContextScopedClaim;
	}
}
