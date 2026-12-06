namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Provides runtime key binding lookup, shortcut text, validation, rebinding, and reset operations,
/// plus a <see cref="BindingsChanged"/> notification.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Mutations run one at a time, in the order they reach the service. The complete candidate state is validated,
/// persisted through the overrides store, and only then published as one immutable snapshot. A concurrent reader
/// therefore never observes data from two rebuilds, and a failed or throwing store call leaves the runtime
/// state unchanged.
/// </description>
/// </item>
/// <item>
/// <description>
/// A mutation continues on whichever thread the store's task completes on, and <see cref="BindingsChanged"/> is raised
/// there unless <see cref="KeyBindingServiceOptions.Dispatcher"/> posts it to the UI thread, which a host whose handler
/// touches the UI sets.
/// </description>
/// </item>
/// <item>
/// <description>
/// A command's bindings can be scoped to a <see cref="KeyBindingDescriptor.Context"/> token.
/// <see langword="null"/> is the only always-active token, and an empty or whitespace-only token is never declared,
/// so a lookup with one resolves only the always-active bindings.
/// </description>
/// </item>
/// <item>
/// <description>
/// Two bindings only compete when their contexts can be active at the same time, so the same chord can be bound in two
/// different contexts.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="Validate"/>, <see cref="ApplyAsync"/>, <see cref="ResetAsync"/> and <see cref="ResetAllAsync"/>
/// validate the state the operation would produce, so a <see cref="KeyBindingOutcome.Conflict"/>
/// or <see cref="KeyBindingOutcome.PrefixConflict"/> can describe a binding that another command keeps or regains
/// when the operation removes or restores an entry.
/// </description>
/// </item>
/// <item>
/// <description>
/// Override entries whose command the catalog does not contain are preserved in every written snapshot, and a claim
/// that would collide with one is refused for every policy.
/// </description>
/// </item>
/// <item>
/// <description>
/// A semantic rejection is reported as a <see cref="KeyBindingOutcome"/> and leaves the state unchanged.
/// A malformed call, such as an uninitialized chord or an undefined policy value, throws instead, before the returned
/// task exists.
/// </description>
/// </item>
/// <item>
/// <description>
/// The <c>commandId</c> parameters reject <see langword="null"/>.
/// An id that no cataloged command has, such as an empty one, is an unknown command and is reported through the outcome
/// rather than by throwing. A canceled token is reported as <see cref="KeyBindingOutcome.Canceled"/>
/// with no state change. Command ids compare ordinally.
/// </description>
/// </item>
/// </list>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface IKeyBindingService : IKeyBindingResolver
{
	/// <summary>
	/// Raised after the runtime maps are rebuilt by an <see cref="ApplyAsync"/>, <see cref="ResetAsync"/>,
	/// <see cref="ResetAllAsync"/> or <see cref="ReloadAsync"/> operation, and after a change of the keyboard layout
	/// rebuilds the shortcut text.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The event data names the command whose bindings changed, or sets
	/// <see cref="BindingsChangedEventArgs.AffectsAllCommands"/> when the change could reach other commands.
	/// An exception that a handler throws goes where the trigger sends it:
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// After a mutation, with no dispatcher, it propagates to the operation after the state was committed, so a caller
	/// that sees the exception must not retry the change.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// After a change of the keyboard layout, with no dispatcher, it is logged and contained, because nothing awaits that
	/// work.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// With a <see cref="KeyBindingServiceOptions.Dispatcher"/> the event is posted, so the exception reaches the
	/// unhandled-exception path of the dispatcher and the operation does not wait for the handler.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// Without a dispatcher, the handlers run while the mutation that raised the event still holds the one-at-a-time
	/// turn of the service, so a handler may start another mutation but must not wait for it synchronously. With a
	/// dispatcher, the event is posted after the state is committed, and a handler never holds the turn.
	/// </para>
	/// </remarks>
	event EventHandler<BindingsChangedEventArgs>? BindingsChanged;

	/// <summary>Lists every context token the catalog declares, or an empty set when it declares none.</summary>
	/// <remarks>
	/// Check the host's context token against this set to catch a typo. An undeclared token resolves
	/// only the always-active bindings, exactly like <see langword="null"/>, so a typo silently disables context
	/// scoping without any error. The comparison is ordinal.
	/// </remarks>
	IReadOnlySet<string> Contexts { get; }

	/// <summary>Returns the bindings that currently dispatch to a command.</summary>
	/// <param name="commandId">The id of the command whose current bindings are returned.</param>
	/// <returns>
	/// The bindings that currently dispatch to the command; an empty list when the command is not cataloged,
	/// was explicitly unbound, or has every binding shadowed by another command's override.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A catalog default that another command's override shadows is omitted in the override's
	/// context until that override is removed; the command's stored bindings are unchanged. Bindings are returned
	/// in stored order: catalog declaration order for a command without an override, otherwise the order
	/// of its override entry.
	/// </remarks>
	IReadOnlyList<KeyChord> GetBindings(string commandId);

	/// <summary>
	/// Returns the shortcut text for a command's current bindings,
	/// rendered by the configured <see cref="IKeyDisplayTextFormatter"/>.
	/// </summary>
	/// <param name="commandId">The id of the command whose shortcut text is returned.</param>
	/// <param name="fallbackText">The text returned when the command has no bindings.</param>
	/// <returns>
	/// The shortcut text for the command's bindings, or <paramref name="fallbackText"/> when the command
	/// has no bindings.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> or <paramref name="fallbackText"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// Multiple bindings are joined with <c> / </c> in stored order.
	/// </remarks>
	string GetShortcutText(string commandId, string fallbackText = "");

	/// <summary>
	/// Validates a proposed binding set for a command without mutating state, under a conflict policy.
	/// </summary>
	/// <param name="commandId">The id of the command the proposed binding set applies to.</param>
	/// <param name="bindings">The proposed binding set to validate.</param>
	/// <param name="conflictPolicy">The policy that controls how chords owned by other commands are treated.</param>
	/// <returns>The outcome of the validation.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> or <paramref name="bindings"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="bindings"/> contains an uninitialized key chord,
	/// or <paramref name="conflictPolicy"/> is not a defined policy value.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The outcome accounts for the command's remapping policy, repeated chords,
	/// conflicts with other commands, and the state the change itself produces. The policy is applied
	/// exactly as <see cref="ApplyAsync"/> applies it, so a <see cref="KeyBindingOutcome.Succeeded"/>
	/// outcome means the proposal passes the checks <see cref="ApplyAsync"/> makes before it persists,
	/// although <see cref="ApplyAsync"/> can still return <see cref="KeyBindingOutcome.PersistenceFailed"/>;
	/// a rejected proposal under the default <see cref="KeyBindingConflictPolicy.Reject"/> does not say
	/// whether <see cref="KeyBindingConflictPolicy.Replace"/> would accept it. The state is not mutated.
	/// </para>
	/// <para>
	/// Failures are reported in this order: <see cref="KeyBindingOutcome.UnknownCommand"/>,
	/// <see cref="KeyBindingOutcome.HostReservedCommand"/>, <see cref="KeyBindingOutcome.HostManagedCommand"/>,
	/// <see cref="KeyBindingOutcome.DuplicateInCommand"/>, <see cref="KeyBindingOutcome.PrefixConflict"/>,
	/// then <see cref="KeyBindingOutcome.Conflict"/>.
	/// </para>
	/// </remarks>
	KeyBindingOutcome Validate(
		string commandId,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy = KeyBindingConflictPolicy.Reject
	);

	/// <summary>
	/// Replaces a command's binding set, persists it through the overrides store, and publishes the new runtime maps.
	/// </summary>
	/// <param name="commandId">The id of the command to rebind.</param>
	/// <param name="bindings">The binding set to store for the command.</param>
	/// <param name="conflictPolicy">The policy that controls how chords owned by other commands are treated.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <returns>The outcome of the operation.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> or <paramref name="bindings"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="bindings"/> contains an uninitialized key chord,
	/// or <paramref name="conflictPolicy"/> is not a defined policy value.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The accepted binding set cannot produce a consistent runtime state. This indicates an internal invariant
	/// violation rather than a rejected proposal; the runtime state and the overrides store are left unchanged.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The proposal is checked against the remapping policy, repeated chords, conflicts with other commands,
	/// and prefix relationships.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// <see cref="KeyBindingConflictPolicy.Reject"/> fails on any conflict,
	/// and <see cref="KeyBindingConflictPolicy.Replace"/> lets the proposal take precedence over remappable commands,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md#overrides-and-precedence">guide</see>
	/// describes.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A conflict with a command that is not <see cref="KeyBindingRemappingPolicy.Remappable"/> is rejected
	/// for both policies, and a prefix relationship is reported as <see cref="KeyBindingOutcome.PrefixConflict"/>
	/// for both.
	/// </description>
	/// </item>
	/// <item>
	/// <description>An empty binding set stores an explicit override that unbinds the command.</description>
	/// </item>
	/// <item>
	/// <description>
	/// Every successful call stores and persists an override entry and raises <see cref="BindingsChanged"/>.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Even when the proposed set equals the current bindings,
	/// the call still raises it, unless <see cref="KeyBindingServiceOptions.SuppressUnchangedApply"/> skips it.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Each call persists the whole override snapshot, so a host that rebinds many commands pays one store write
	/// per call.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The snapshot is persisted before the runtime state changes. When the store reports
	/// failure or throws, no runtime state changes and <see cref="KeyBindingOutcome.PersistenceFailed"/> is returned,
	/// or the exception propagates.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	Task<KeyBindingOutcome> ApplyAsync(
		string commandId,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy = KeyBindingConflictPolicy.Reject,
		CancellationToken cancellationToken = default
	);

	/// <summary>Removes the override for a single command, falling back to catalog defaults.</summary>
	/// <param name="commandId">The id of the command whose override is removed.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <returns>The outcome of the operation.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The resulting binding set cannot produce a consistent runtime state.
	/// This indicates an internal invariant violation; the runtime state and the overrides store are left unchanged.
	/// </exception>
	/// <remarks>
	/// The operation is a no-op that returns <see cref="KeyBindingOutcome.Succeeded"/> when the command
	/// has no override, and returns <see cref="KeyBindingOutcome.UnknownCommand"/> for an uncataloged command.
	/// It is not policy-checked, so it removes the override for any cataloged command. A restored default
	/// that collides with another command's binding is refused with no state change. A default that another command's
	/// override shadows is restored but stays shadowed, so the command can end up with no dispatching binding
	/// while the operation still reports <see cref="KeyBindingOutcome.Succeeded"/>.
	/// </remarks>
	Task<KeyBindingOutcome> ResetAsync(string commandId, CancellationToken cancellationToken = default);

	/// <summary>Removes all overrides for cataloged commands, falling back to catalog defaults.</summary>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <returns>The outcome of the operation.</returns>
	/// <exception cref="InvalidOperationException">
	/// The resulting binding set cannot produce a consistent runtime state.
	/// This indicates an internal invariant violation; the runtime state and the overrides store are left unchanged.
	/// </exception>
	/// <remarks>
	/// Preserved entries (overrides whose command the catalog does not contain) are kept.
	/// The operation is a no-op that returns <see cref="KeyBindingOutcome.Succeeded"/> when the applied overrides
	/// contain no cataloged entry. Every restored default is validated against the rest of the state, so the operation
	/// reports <see cref="KeyBindingOutcome.Conflict"/> without changing anything when a restored default collides
	/// with an override entry it preserves.
	/// </remarks>
	Task<KeyBindingOutcome> ResetAllAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Validates a proposal as <see cref="Validate"/> does and also names the command and the chord of the collision.
	/// </summary>
	/// <param name="commandId">The id of the command to rebind.</param>
	/// <param name="bindings">The proposed binding set for the command.</param>
	/// <param name="conflictPolicy">The policy that controls how chords owned by other commands are treated.</param>
	/// <returns>
	/// The outcome of <see cref="Validate"/>, and for a conflict the owner and the chord when a command owns it.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> or <paramref name="bindings"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="bindings"/> contains an uninitialized key chord,
	/// or <paramref name="conflictPolicy"/> is not a defined policy value.
	/// </exception>
	/// <remarks>
	/// A remap surface names the command that owns a colliding chord from the result.
	/// </remarks>
	KeyBindingValidationResult ValidateDetailed(
		string commandId,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy = KeyBindingConflictPolicy.Reject
	);

	/// <summary>
	/// Lists the pairs of bindings that are legal as they are spelled and that the active keyboard layout makes name
	/// one key.
	/// </summary>
	/// <returns>
	/// One collision for each pair of co-active bindings of two commands whose chords pair up stroke for stroke
	/// under the current layout; an empty list when no pair collides.
	/// </returns>
	/// <remarks>
	/// The query changes nothing and raises nothing. A key binding editor shows each result
	/// as a warning, so a user who switches layouts sees which bindings now compete: a stroke by position names the key
	/// that the layout gives its place, so <c>Control+[Z]</c> of one command and <c>Control+W</c> of another collide
	/// on AZERTY only. The service refuses such a pair only when a user proposes it; until then the dispatcher
	/// runs the binding by character when both readings of a press are bound. Where the source of the layout learns
	/// it from key presses, the answer holds the places pressed so far.
	/// </remarks>
	IReadOnlyList<KeyBindingLayoutCollision> GetLayoutCollisions();

	/// <summary>Reads the overrides from the store again, validates them, and publishes them as one change.</summary>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <returns>
	/// <see cref="KeyBindingOutcome.Succeeded"/> when the reloaded overrides were applied
	/// and <see cref="BindingsChanged"/> was raised, <see cref="KeyBindingOutcome.InvalidOverrides"/> when the store
	/// returned a document that cannot be applied or threw <see cref="InvalidDataException"/>
	/// because it cannot read its document, or <see cref="KeyBindingOutcome.Canceled"/>.
	/// </returns>
	/// <remarks>
	/// A host that watches the settings document calls it when the file changes, so it keeps the subscribers
	/// of <see cref="BindingsChanged"/> instead of creating the service again. The event of a successful
	/// reload sets <see cref="BindingsChangedEventArgs.AffectsAllCommands"/>. A reload that returns
	/// <see cref="KeyBindingOutcome.InvalidOverrides"/> leaves the runtime state as it was and logs the reason once as a
	/// warning, and a store that throws any other exception propagates it and changes nothing, such as the
	/// <see cref="IOException"/> of a file that is locked now.
	/// </remarks>
	Task<KeyBindingOutcome> ReloadAsync(CancellationToken cancellationToken = default);
}
