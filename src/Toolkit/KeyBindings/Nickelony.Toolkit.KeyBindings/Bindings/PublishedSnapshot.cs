using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// The runtime lookup maps, published as one immutable snapshot so a concurrent reader never observes
/// the command-to-bindings map and the chord-to-command map from different rebuilds.
/// </summary>
/// <remarks>
/// <see cref="CommandsByChord"/> and <see cref="CommandsByChordPrefix"/>
/// are keyed by a context and a chord, so the same chord can be bound in two contexts
/// that are never active at the same time. <see cref="ContextScopedChords"/> holds every chord bound in a context
/// other than the always-active one, which is how a co-active collision with an always-active binding is detected.
/// </remarks>
internal sealed class PublishedSnapshot
{
	/// <summary>
	/// Creates a snapshot of the given maps, with no shortcut text until <see cref="WithShortcutText"/> adds it.
	/// </summary>
	/// <param name="bindingsByCommand">The bindings that dispatch per command, in stored order.</param>
	/// <param name="commandsByChord">The command a context-and-chord resolves to.</param>
	/// <param name="commandsByChordPrefix">
	/// The commands whose dispatching chords start with each strict prefix, per context.
	/// </param>
	/// <param name="shadowedCommandsByChordPrefix">
	/// The always-active commands that a context cannot reach under each strict prefix.
	/// </param>
	/// <param name="contextScopedChords">Every chord bound in a context other than the always-active one.</param>
	internal PublishedSnapshot(
		FrozenDictionary<string, IReadOnlyList<KeyChord>> bindingsByCommand,
		FrozenDictionary<ContextChord, string> commandsByChord,
		FrozenDictionary<ContextChord, ImmutableArray<string>> commandsByChordPrefix,
		FrozenDictionary<ContextChord, ImmutableArray<string>> shadowedCommandsByChordPrefix,
		FrozenSet<KeyChord> contextScopedChords
	)
	{
		BindingsByCommand = bindingsByCommand;
		CommandsByChord = commandsByChord;
		CommandsByChordPrefix = commandsByChordPrefix;
		ShadowedCommandsByChordPrefix = shadowedCommandsByChordPrefix;
		ContextScopedChords = contextScopedChords;
		ShortcutTextByCommand = FrozenDictionary<string, string>.Empty;
	}

	/// <summary>The bindings that dispatch per command, in stored order.</summary>
	/// <remarks>
	/// Each list is immutable and boxed once when the maps are built, so a read returns the same instance every time
	/// instead of boxing a copy.
	/// </remarks>
	internal FrozenDictionary<string, IReadOnlyList<KeyChord>> BindingsByCommand { get; }

	/// <summary>The id of the command a context-and-chord resolves to.</summary>
	internal FrozenDictionary<ContextChord, string> CommandsByChord { get; }

	/// <summary>The commands whose dispatching chords start with each strict prefix, per context.</summary>
	/// <remarks>
	/// A key is a strict prefix of a dispatching chord together with the context of that chord, and its value lists
	/// each command that chord belongs to once, so a probe that asks whether a command can still complete the prefix
	/// reads one bucket.
	/// </remarks>
	internal FrozenDictionary<ContextChord, ImmutableArray<string>> CommandsByChordPrefix { get; }

	/// <summary>Every chord bound in a context other than the always-active one.</summary>
	internal FrozenSet<KeyChord> ContextScopedChords { get; }

	/// <summary>The shortcut text of every command that has a dispatching binding, in the form a host renders.</summary>
	/// <remarks>
	/// Precomputed because a host renders it on every menu or toolbar pass, and it travels
	/// inside the snapshot so a concurrent reader sees the texts and the bindings they were built from together.
	/// A command without a dispatching binding has no entry and falls back.
	/// </remarks>
	internal FrozenDictionary<string, string> ShortcutTextByCommand { get; private init; }

	/// <summary>
	/// The always-active commands that a context cannot reach under a prefix, per context and prefix.
	/// </summary>
	/// <remarks>
	/// A key is a strict prefix together with a context. Its value lists each always-active command whose every chord
	/// under the prefix is claimed in that context by another command, so a probe in that context leaves the command
	/// out of the always-active bucket.
	/// </remarks>
	internal FrozenDictionary<ContextChord, ImmutableArray<string>> ShadowedCommandsByChordPrefix { get; }

	/// <summary>
	/// Resolves the command a chord dispatches to in a context: the context's own binding first,
	/// then the always-active binding.
	/// </summary>
	/// <param name="chord">The chord to resolve.</param>
	/// <param name="context">The active context token, or <see langword="null"/> for the always-active context.</param>
	/// <param name="commandId">
	/// Receives the id of the command the chord dispatches to when the method returns <see langword="true"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the chord dispatches to a command
	/// in the context; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool TryGetCommandId(KeyChord chord, string? context, [NotNullWhen(true)] out string? commandId) =>
		BindingClaimRules.TryGetOwner(CommandsByChord, chord, context, owner: out commandId);

	/// <summary>Resolves the command that one tier of claims dispatches a chord to in a context.</summary>
	/// <param name="chord">The chord to resolve.</param>
	/// <param name="context">The active context token, or <see langword="null"/> for the always-active context.</param>
	/// <param name="tier">The group of claims to ask.</param>
	/// <param name="commandId">Receives the id of the command when the method returns <see langword="true"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the tier dispatches the chord to a command; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The context tier has no claim when there is no active context. The always-active tier has none for a chord
	/// that the context claims itself, because the claim of the context shadows it, so asking the context tier
	/// and then the always-active tier gives the answer of the lookup that takes no tier.
	/// </remarks>
	internal bool TryGetCommandId(KeyChord chord, string? context, KeyBindingTier tier, [NotNullWhen(true)] out string? commandId)
	{
		if (tier == KeyBindingTier.Context)
		{
			commandId = null;
			return context is not null && CommandsByChord.TryGetValue(new ContextChord(context, chord), out commandId);
		}

		if (context is not null && CommandsByChord.ContainsKey(new ContextChord(context, chord)))
		{
			commandId = null;
			return false;
		}

		return CommandsByChord.TryGetValue(new ContextChord(ContextChord.Always, chord), out commandId);
	}

	/// <summary>Determines whether a predicate accepts a command that can complete a prefix in a context.</summary>
	/// <param name="context">The active context token, or <see langword="null"/> for the always-active context.</param>
	/// <param name="prefix">The strict prefix to complete.</param>
	/// <param name="commandPredicate">
	/// Decides whether a command counts, from its id; it is called once per command, until it accepts one.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the predicate accepts such a command; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The commands of the context are offered first, then the always-active commands that the context
	/// does not shadow, because a shadowed chord resolves to the command of the context and no stroke completes
	/// it for the always-active one.
	/// </remarks>
	internal bool AcceptsCommandUnderPrefix(string? context, KeyChord prefix, Func<string, bool> commandPredicate)
	{
		return AcceptsCommandUnderPrefix(context, prefix, tier: KeyBindingTier.Context, commandPredicate)
			|| AcceptsCommandUnderPrefix(context, prefix, tier: KeyBindingTier.AlwaysActive, commandPredicate);
	}

	/// <summary>
	/// Determines whether a predicate accepts a command of one tier that can complete a prefix in a context.
	/// </summary>
	/// <param name="context">The active context token, or <see langword="null"/> for the always-active context.</param>
	/// <param name="prefix">The strict prefix to complete.</param>
	/// <param name="tier">The group of claims to ask.</param>
	/// <param name="commandPredicate">
	/// Decides whether a command counts, from its id; it is called once per command, until it accepts one.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the predicate accepts such a command; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The context tier offers no command when there is no active context. The always-active tier leaves
	/// out the commands that the context shadows under the prefix.
	/// </remarks>
	internal bool AcceptsCommandUnderPrefix(string? context, KeyChord prefix, KeyBindingTier tier, Func<string, bool> commandPredicate)
	{
		if (tier == KeyBindingTier.Context)
			return context is not null && AcceptsCommand(new ContextChord(context, prefix), shadowed: default, commandPredicate);

		ImmutableArray<string> shadowed = default;

		if (context is not null)
			ShadowedCommandsByChordPrefix.TryGetValue(new ContextChord(context, prefix), out shadowed);

		return AcceptsCommand(new ContextChord(ContextChord.Always, prefix), shadowed, commandPredicate);
	}

	private bool AcceptsCommand(ContextChord prefix, ImmutableArray<string> shadowed, Func<string, bool> commandPredicate)
	{
		if (!CommandsByChordPrefix.TryGetValue(prefix, out ImmutableArray<string> commands))
			return false;

		foreach (string commandId in commands)
		{
			if (!shadowed.IsDefaultOrEmpty && shadowed.Contains(commandId, StringComparer.Ordinal))
				continue;

			if (commandPredicate(commandId))
				return true;
		}

		return false;
	}

	/// <summary>
	/// Determines whether any command other than one dispatches different bindings in a later snapshot.
	/// </summary>
	/// <param name="later">The snapshot to compare with.</param>
	/// <param name="excluded">The id of the command to leave out of the comparison.</param>
	/// <returns>
	/// <see langword="true"/> when a command other than <paramref name="excluded"/> dispatches other chords,
	/// or the same chords in another order; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// Both snapshots come from one catalog, so each lists the same commands.
	/// </remarks>
	internal bool DiffersForCommandsOtherThan(PublishedSnapshot later, string excluded)
	{
		foreach ((string commandId, IReadOnlyList<KeyChord> bindings) in BindingsByCommand)
		{
			if (string.Equals(commandId, excluded, StringComparison.Ordinal))
				continue;

			if (
				!later.BindingsByCommand.TryGetValue(commandId, out IReadOnlyList<KeyChord>? laterBindings)
				|| !HaveSameChords(bindings, laterBindings)
			)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Determines whether another snapshot of the same catalog dispatches the same chords to every command.
	/// </summary>
	internal bool HasSameBindingsAs(PublishedSnapshot other) => !DiffersForCommandsOtherThan(other, excluded: string.Empty);

	private static bool HaveSameChords(IReadOnlyList<KeyChord> first, IReadOnlyList<KeyChord> second)
	{
		if (first.Count != second.Count)
			return false;

		for (int index = 0; index < first.Count; index++)
		{
			if (!first[index].Equals(second[index]))
				return false;
		}

		return true;
	}

	/// <summary>
	/// Returns a copy of the maps that carries the shortcut text of each command with a dispatching binding.
	/// </summary>
	/// <param name="formatter">The formatter that renders each chord.</param>
	/// <param name="layout">
	/// The layout under which the formatter resolves a stroke by position and labels a punctuation key.
	/// </param>
	/// <remarks>
	/// The shortcut text of a command is fixed by its bindings and the layout, so it is computed once when the maps
	/// are published instead of on every read. Each publish formats every command again instead of carrying
	/// the previous texts forward, so a formatter that reads state outside the chord, such as a culture,
	/// is current after the next publish, and so is the text of a layout that changed.
	/// </remarks>
	internal PublishedSnapshot WithShortcutText(IKeyDisplayTextFormatter formatter, KeyLayout layout)
	{
		var shortcutTextByCommand = new Dictionary<string, string>(BindingsByCommand.Count, StringComparer.Ordinal);

		foreach (KeyValuePair<string, IReadOnlyList<KeyChord>> entry in BindingsByCommand)
		{
			if (entry.Value.Count > 0)
				shortcutTextByCommand[entry.Key] = string.Join(" / ", entry.Value.Select(binding => formatter.GetDisplayText(binding, layout)));
		}

		return new PublishedSnapshot(BindingsByCommand, CommandsByChord, CommandsByChordPrefix, ShadowedCommandsByChordPrefix, ContextScopedChords)
		{
			ShortcutTextByCommand = shortcutTextByCommand.ToFrozenDictionary(StringComparer.Ordinal),
		};
	}
}
