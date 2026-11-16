using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>The claims collected so far, indexed by chord so that the co-active lookup does not scan them.</summary>
/// <remarks>
/// A claim enters through <see cref="Add"/> only, so the index of context-scoped claims cannot drift from the owners.
/// </remarks>
internal sealed class ClaimSet
{
	private readonly Dictionary<ContextChord, string> _owners = [];

	// The first context-scoped claim added for each chord. A later claim of the same chord never replaces it, so a conflict
	// message names the same claim however many claims follow.
	private readonly Dictionary<KeyChord, ContextChord> _firstScopedClaims = [];

	private readonly HashSet<KeyChord> _scopedChords = [];

	/// <summary>The command that owns each claim.</summary>
	internal IReadOnlyDictionary<ContextChord, string> Owners => _owners;

	/// <summary>Every chord that has a context-scoped claim.</summary>
	internal IReadOnlySet<KeyChord> ScopedChords => _scopedChords;

	/// <summary>Records a claim, replacing the owner of an equal claim.</summary>
	/// <param name="claim">The context and chord that is claimed.</param>
	/// <param name="owner">The id of the command that claims it.</param>
	internal void Add(ContextChord claim, string owner)
	{
		_owners[claim] = owner;

		if (claim.Context is null)
			return;

		_firstScopedClaims.TryAdd(claim.Chord, claim);
		_scopedChords.Add(claim.Chord);
	}

	/// <summary>Looks up the owner of one exact claim.</summary>
	/// <param name="claim">The context and chord to look up.</param>
	/// <param name="owner">Receives the owner when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the claim exists; otherwise, <see langword="false"/>.</returns>
	internal bool TryGetOwner(ContextChord claim, [NotNullWhen(true)] out string? owner) => _owners.TryGetValue(claim, out owner);

	/// <summary>Looks up a context-scoped claim of a chord.</summary>
	/// <param name="chord">The chord to look up.</param>
	/// <param name="claim">
	/// Receives the first context-scoped claim added for the chord when the method returns <see langword="true"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when a context-scoped claim of the chord exists; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool TryGetScopedClaim(KeyChord chord, out ContextChord claim) => _firstScopedClaims.TryGetValue(chord, out claim);
}
