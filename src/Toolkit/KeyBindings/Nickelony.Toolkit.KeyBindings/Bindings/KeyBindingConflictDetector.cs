using Nickelony.Toolkit.KeyBindings.OverrideEntries;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Detects whether a proposed change to the bindings collides with the bindings that exist.</summary>
/// <remarks>
/// <see cref="Analyze(KeyBindingDescriptor, IReadOnlyList{KeyChord}, KeyBindingConflictPolicy, PublishedSnapshot, out Dictionary{string, List{KeyChord}})"/>
/// judges a proposal against the published maps. <see cref="CollidesWithPreservedEntry"/> judges a candidate state against the override
/// entries whose commands the catalog does not contain, which no map holds. The co-active claim and strict-prefix rules are owned
/// by <see cref="BindingClaimRules"/>.
/// </remarks>
internal sealed class KeyBindingConflictDetector
{
	private readonly KeyBindingCatalog _catalog;
	private readonly IReadOnlySet<string> _catalogCommandIds;
	private readonly KeyBindingOverrideCodec _overrideCodec;

	/// <param name="catalog">The catalog that supplies the descriptor of a command that owns a colliding chord.</param>
	/// <param name="catalogCommandIds">The ids of every cataloged command; an override entry outside this set is preserved.</param>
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
	/// <param name="conflictsByOwner">Receives the conflicting chords per command when the analysis succeeds.</param>
	/// <returns>
	/// <see cref="KeyBindingOutcome.Succeeded"/> when the proposal passes the policy,
	/// <see cref="KeyBindingOutcome.PrefixConflict"/> for a strict prefix relationship, or <see cref="KeyBindingOutcome.Conflict"/> when the policy
	/// rejects an exact collision.
	/// </returns>
	/// <remarks>
	/// The policy is applied exactly as the service's apply path applies it, and a prefix relationship is reported before the exact
	/// conflicts and is never resolved by either policy. Only bindings co-active with the proposal compete; an always-active proposal
	/// competes with every context, including context-scoped bindings a lookup of the always-active context alone never reaches. One snapshot backs
	/// the whole analysis.
	/// </remarks>
	internal KeyBindingOutcome Analyze(
		KeyBindingDescriptor descriptor,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy,
		PublishedSnapshot published,
		out Dictionary<string, List<KeyChord>> conflictsByOwner
	)
	{
		return Analyze(descriptor, bindings, conflictPolicy, published, out conflictsByOwner, conflictingCommandId: out _, conflictingChord: out _);
	}

	/// <summary>Analyzes the proposed bindings and also names the command and the chord of an exact collision that the policy refuses.</summary>
	/// <param name="descriptor">The descriptor of the command the proposal applies to.</param>
	/// <param name="bindings">The proposed binding set.</param>
	/// <param name="conflictPolicy">The policy that controls how chords owned by other commands are treated.</param>
	/// <param name="published">The published maps to analyze against.</param>
	/// <param name="conflictsByOwner">Receives the conflicting chords per command when the analysis succeeds.</param>
	/// <param name="conflictingCommandId">
	/// The command that owns the refused chord, or <see langword="null"/> for any other outcome and when no command owns it, as with a context-scoped
	/// claim that an always-active proposal collides with.
	/// </param>
	/// <param name="conflictingChord">The refused chord, or <see langword="null"/> when <paramref name="conflictingCommandId"/> is.</param>
	internal KeyBindingOutcome Analyze(
		KeyBindingDescriptor descriptor,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy,
		PublishedSnapshot published,
		out Dictionary<string, List<KeyChord>> conflictsByOwner,
		out string? conflictingCommandId,
		out KeyChord? conflictingChord
	)
	{
		conflictsByOwner = new Dictionary<string, List<KeyChord>>(StringComparer.Ordinal);
		conflictingCommandId = null;
		conflictingChord = null;

		string? context = descriptor.Context;

		// A prefix relationship is a declaration error rather than a competing claim: the shorter chord
		// always resolves first, so the longer one could never dispatch. It is reported before the exact
		// conflicts so that Replace cannot silently accept a set that leaves one of its chords unreachable.
		foreach (KeyChord binding in bindings)
		{
			if (
				BindingClaimRules.HasPrefixRelationship(
					commandsByChord: published.CommandsByChord,
					contextScopedChords: published.ContextScopedChords,
					chord: binding,
					command: descriptor.CommandId,
					context
				) || IsPrefixOfAnotherInSet(bindings, binding)
			)
			{
				return KeyBindingOutcome.PrefixConflict;
			}
		}

		foreach (KeyChord binding in bindings)
		{
			if (
				!published.TryGetCommandId(chord: binding, context, out string? owner)
				|| string.Equals(owner, descriptor.CommandId, StringComparison.Ordinal)
			)
			{
				// A lookup of the always-active context alone never reaches a context-scoped binding, but an
				// always-active proposal is active in every context, so a context-scoped claim still
				// competes with it.
				if (context is not null || !published.ContextScopedChords.Contains(binding))
					continue;

				return KeyBindingOutcome.Conflict;
			}

			if (
				conflictPolicy == KeyBindingConflictPolicy.Reject
				|| !_catalog.TryGetDescriptor(owner, out KeyBindingDescriptor? ownerDescriptor)
				|| ownerDescriptor.RemappingPolicy != KeyBindingRemappingPolicy.Remappable
			)
			{
				conflictingCommandId = owner;
				conflictingChord = binding;

				return KeyBindingOutcome.Conflict;
			}

			if (!conflictsByOwner.TryGetValue(owner, out List<KeyChord>? ownerConflicts))
			{
				ownerConflicts = [];
				conflictsByOwner.Add(owner, ownerConflicts);
			}

			ownerConflicts.Add(binding);
		}

		return KeyBindingOutcome.Succeeded;
	}

	/// <summary>
	/// Determines whether a candidate introduces a claim that collides with a preserved override entry: one whose command id the catalog
	/// does not contain.
	/// </summary>
	/// <param name="candidate">The runtime maps of the candidate state.</param>
	/// <param name="appliedOverrides">The override state currently applied.</param>
	/// <param name="currentPublished">The runtime maps currently published.</param>
	/// <returns><see langword="true"/> when a newly introduced claim collides with a preserved entry; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// A preserved entry is not in the runtime maps, but a later run may catalog its command, so a colliding claim (the same chord, or a strict
	/// prefix relationship in either direction) is refused. Only claims the current state does not already hold are compared, and preserved strokes
	/// are parsed without logging.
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

	/// <summary>Determines whether a chord in a proposed set is a strict prefix of another chord in the same set.</summary>
	private static bool IsPrefixOfAnotherInSet(IReadOnlyList<KeyChord> bindings, KeyChord chord)
	{
		foreach (KeyChord candidate in bindings)
		{
			if (BindingClaimRules.IsStrictPrefix(chord, candidate))
				return true;
		}

		return false;
	}
}
