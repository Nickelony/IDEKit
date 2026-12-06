using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Runtime key binding service: the default <see cref="IKeyBindingService"/> implementation.</summary>
/// <remarks>
/// <para>
/// The contract lives on <see cref="IKeyBindingService"/>. This implementation owns
/// the runtime state; an internal builder constructs the maps and an internal detector analyzes proposals.
/// <see cref="CreateAsync"/> reads the overrides store once, <see cref="Create"/> reads none, and each committed
/// mutation persists a snapshot before it publishes the rebuilt maps. Mutations run one at a time, in the order
/// they acquire the service.
/// </para>
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The mutation gate is never disposed on purpose; a mutation still waiting on it must not fault with an ObjectDisposedException."
)]
public sealed partial class KeyBindingService : IKeyBindingService
{
	[LoggerMessage(
		EventId = 4005,
		EventName = "UnknownOverrideCommand",
		Level = LogLevel.Warning,
		Message = "Key binding override for command '{CommandId}' ignored because the catalog does not contain it. The entry is preserved."
	)]
	private static partial void LogUnknownOverrideCommand(ILogger logger, string commandId);

	[LoggerMessage(
		EventId = 4008,
		EventName = "LayoutChangeNotApplied",
		Level = LogLevel.Warning,
		Message = "The key bindings could not finish a change of the keyboard layout: either the shortcut text could not be rebuilt, and the previous text stays, or a handler of BindingsChanged threw after the text was rebuilt."
	)]
	private static partial void LogLayoutChangeNotApplied(ILogger logger, Exception exception);

	[LoggerMessage(
		EventId = 4009,
		EventName = "OverridesRefused",
		Level = LogLevel.Warning,
		Message = "The reloaded key binding overrides were refused, so the bindings in use stay: {Reason}"
	)]
	private static partial void LogOverridesRefused(ILogger logger, string reason);

	private readonly ILogger _logger;
	private readonly IKeyDisplayTextFormatter _displayTextFormatter;
	private readonly bool _suppressUnchangedApply;
	private readonly IUiDispatcher? _dispatcher;
	private readonly IKeyLayoutSource? _layoutSource;
	private readonly KeyBindingCatalog _catalog;
	private readonly IKeyBindingOverrideStore _overridesStore;
	private readonly KeyBindingMapBuilder _mapBuilder;
	private readonly KeyBindingConflictDetector _conflictDetector;
	private readonly KeyBindingOverrideCodec _overrideCodec;
	private readonly SemaphoreSlim _mutationGate = new(1, 1);

	private readonly FrozenSet<string> _catalogCommandIds;
	private readonly FrozenSet<string> _contexts;

	// The applied overrides are swapped as one immutable snapshot, like _published, so a reader sees a whole value of each, never a
	// half-built one.

	// The two fields are swapped one after the other, so a Validate that overlaps a commit can pair the maps of one state with the
	// overrides of the other; mutations run one at a time, and a reader that overlaps one gets an advisory answer.
	private volatile KeyBindingOverrides _appliedOverrides;

	private volatile PublishedSnapshot _published;

	/// <summary>Loads the overrides from the store and creates the service over them.</summary>
	/// <param name="catalog">The catalog that supplies descriptors and default bindings.</param>
	/// <param name="overridesStore">
	/// The store that supplies the initial overrides and persists every committed mutation.
	/// Its <see cref="IKeyBindingOverrideStore.LoadAsync"/> is called once, by this method.
	/// </param>
	/// <param name="options">The optional display-text formatter, dispatcher and behavior for the service.</param>
	/// <param name="logger">
	/// The logger for override diagnostics: host-reserved, invalid, or unknown entries;
	/// <see langword="null"/> discards them.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the load.</param>
	/// <returns>The service, with the loaded overrides applied.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="catalog"/> or <paramref name="overridesStore"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidDataException">
	/// The overrides cannot be used, because one of these holds:
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The overrides contain a <see langword="null"/> override list, entry, command id, binding list, binding entry, stroke
	/// list or stroke element.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The overrides use a schema version that is neither <see cref="KeyBindingOverrides.CurrentVersion"/> nor the version
	/// before it.
	/// </description>
	/// </item>
	/// <item><description>The overrides contain more than one entry for the same command id.</description></item>
	/// <item>
	/// <description>
	/// The overrides bind a chord that an unremappable command owns, or that would displace a context-scoped default.
	/// </description>
	/// </item>
	/// <item><description>The overrides bind the same chord to two commands in co-active contexts.</description></item>
	/// <item>
	/// <description>
	/// The overrides bind two chords where one is a strict prefix of the other in a co-active context.
	/// </description>
	/// </item>
	/// </list>
	/// The store may also throw it, because it cannot read its document.
	/// </exception>
	/// <exception cref="InvalidOperationException">The store returned <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// The method loads the document and passes it to <see cref="Create"/>,
	/// which checks it. Malformed overrides are reported before an unsupported schema version.
	/// A store that throws propagates its exception: the <see cref="InvalidDataException"/> of a store that cannot read its
	/// document, or the <see cref="IOException"/> of one that cannot open it now, as <c>JsonKeyBindingOverrideStore</c> does
	/// for a locked file. A host that starts again from the catalog defaults then calls <see cref="Create"/> with an empty
	/// document.
	/// </remarks>
	public static async Task<KeyBindingService> CreateAsync(
		KeyBindingCatalog catalog,
		IKeyBindingOverrideStore overridesStore,
		KeyBindingServiceOptions? options = null,
		ILogger? logger = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(catalog);
		ArgumentNullException.ThrowIfNull(overridesStore);

		cancellationToken.ThrowIfCancellationRequested();

		KeyBindingOverrides loadedOverrides =
			await overridesStore.LoadAsync(cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException("The overrides store must return a non-null instance.");

		return Create(catalog, overridesStore, initialOverrides: loadedOverrides, options, logger);
	}

	/// <summary>
	/// Creates the service over overrides the host already holds, and saves every committed mutation through the store.
	/// </summary>
	/// <param name="catalog">The catalog that supplies descriptors and default bindings.</param>
	/// <param name="overridesStore">
	/// The store that persists every committed mutation and that <see cref="IKeyBindingService.ReloadAsync"/>
	/// reads again.
	/// </param>
	/// <param name="initialOverrides">
	/// The overrides to apply. The service keeps its own copy, so the host may change or drop the instance afterwards.
	/// </param>
	/// <param name="options">The optional display-text formatter, dispatcher and behavior for the service.</param>
	/// <param name="logger">
	/// The logger for override diagnostics: host-reserved, invalid, or unknown entries;
	/// <see langword="null"/> discards them.
	/// </param>
	/// <returns>The service, with the initial overrides applied.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="catalog"/>, <paramref name="overridesStore"/> or <paramref name="initialOverrides"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidDataException">
	/// The overrides cannot be used, because one of these holds:
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The overrides contain a <see langword="null"/> override list, entry, command id, binding list, binding entry, stroke
	/// list or stroke element.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The overrides use a schema version that is neither <see cref="KeyBindingOverrides.CurrentVersion"/> nor the version
	/// before it.
	/// </description>
	/// </item>
	/// <item><description>The overrides contain more than one entry for the same command id.</description></item>
	/// <item>
	/// <description>
	/// The overrides bind a chord that an unremappable command owns, or that would displace a context-scoped default.
	/// </description>
	/// </item>
	/// <item><description>The overrides bind the same chord to two commands in co-active contexts.</description></item>
	/// <item>
	/// <description>
	/// The overrides bind two chords where one is a strict prefix of the other in a co-active context.
	/// </description>
	/// </item>
	/// </list>
	/// </exception>
	/// <remarks>
	/// <para>
	/// The method never calls the store, so a host
	/// composes the service synchronously, such as in a dependency-injection factory, with the document it read
	/// through a path of its own. The empty document <c>new KeyBindingOverrides()</c> starts from the catalog defaults,
	/// and every later mutation still saves through <paramref name="overridesStore"/>; a store that guards a damaged
	/// document refuses those saves, which the mutation reports as <see cref="KeyBindingOutcome.PersistenceFailed"/>.
	/// </para>
	/// <para>
	/// Malformed overrides are reported before an unsupported schema version.
	/// </para>
	/// </remarks>
	public static KeyBindingService Create(
		KeyBindingCatalog catalog,
		IKeyBindingOverrideStore overridesStore,
		KeyBindingOverrides initialOverrides,
		KeyBindingServiceOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(catalog);
		ArgumentNullException.ThrowIfNull(overridesStore);
		ArgumentNullException.ThrowIfNull(initialOverrides);

		return new KeyBindingService(catalog, overridesStore, initialOverrides, options: options ?? KeyBindingServiceOptions.Default, logger);
	}

	private KeyBindingService(
		KeyBindingCatalog catalog,
		IKeyBindingOverrideStore overridesStore,
		KeyBindingOverrides initialOverrides,
		KeyBindingServiceOptions options,
		ILogger? logger
	)
	{
		_logger = logger ?? NullLogger.Instance;
		_displayTextFormatter = options.DisplayTextFormatter;
		_suppressUnchangedApply = options.SuppressUnchangedApply;
		_dispatcher = options.Dispatcher;
		_layoutSource = options.LayoutSource;
		_catalog = catalog;
		_overridesStore = overridesStore;
		_overrideCodec = new KeyBindingOverrideCodec(_logger);
		_mapBuilder = new KeyBindingMapBuilder(catalog, logger: _logger, displayTextFormatter: _displayTextFormatter, overrideCodec: _overrideCodec);
		_catalogCommandIds = catalog.Descriptors.Select(descriptor => descriptor.CommandId).ToFrozenSet(StringComparer.Ordinal);
		_conflictDetector = new KeyBindingConflictDetector(catalog, _catalogCommandIds, _overrideCodec);

		_contexts = catalog.Descriptors.Select(descriptor => descriptor.Context).OfType<string>().ToFrozenSet(StringComparer.Ordinal);

		if (!TryBuildMaps(initialOverrides, out KeyBindingOverrides? current, out PublishedSnapshot? maps, out string? refusal))
			throw new InvalidDataException(refusal);

		LogUnknownOverrideEntries(current);

		_appliedOverrides = CloneAtCurrentVersion(current);
		_published = maps.WithShortcutText(_displayTextFormatter, Layout);

		if (_layoutSource is not null)
			WeakLayoutSubscription.Attach(_layoutSource, this);
	}

	/// <inheritdoc cref="IKeyBindingService.BindingsChanged"/>
	public event EventHandler<BindingsChangedEventArgs>? BindingsChanged;

	/// <inheritdoc cref="IKeyBindingResolver.TryGetCommandId(KeyChord, string?, out string?)"/>
	public bool TryGetCommandId(KeyChord keyChord, string? context, [NotNullWhen(true)] out string? commandId) =>
		_published.TryGetCommandId(keyChord, context, out commandId);

	/// <inheritdoc cref="IKeyBindingResolver.TryGetCommandId(KeyChord, string?, KeyBindingTier, out string?)"/>
	public bool TryGetCommandId(KeyChord keyChord, string? context, KeyBindingTier tier, [NotNullWhen(true)] out string? commandId) =>
		_published.TryGetCommandId(chord: keyChord, context, tier, out commandId);

	/// <inheritdoc cref="IKeyBindingResolver.IsChordPrefix(KeyChord, string?, Func{string, bool})"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandPredicate"/> is <see langword="null"/>.
	/// </exception>
	public bool IsChordPrefix(KeyChord keyChord, string? context, Func<string, bool> commandPredicate)
	{
		ArgumentNullException.ThrowIfNull(commandPredicate);

		PublishedSnapshot published = _published;

		return published.AcceptsCommandUnderPrefix(context, keyChord, commandPredicate);
	}

	/// <inheritdoc cref="IKeyBindingResolver.IsChordPrefix(KeyChord, string?, KeyBindingTier, Func{string, bool})"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandPredicate"/> is <see langword="null"/>.
	/// </exception>
	public bool IsChordPrefix(KeyChord keyChord, string? context, KeyBindingTier tier, Func<string, bool> commandPredicate)
	{
		ArgumentNullException.ThrowIfNull(commandPredicate);

		PublishedSnapshot published = _published;

		return published.AcceptsCommandUnderPrefix(context, prefix: keyChord, tier, commandPredicate);
	}

	/// <summary>
	/// The keyboard layout that is active now, or <see cref="KeyLayout.UsQwerty"/> when the options name no source.
	/// </summary>
	private KeyLayout Layout => _layoutSource?.Current ?? KeyLayout.UsQwerty;

	/// <inheritdoc cref="IKeyBindingService.Contexts"/>
	public IReadOnlySet<string> Contexts => _contexts;

	/// <inheritdoc cref="IKeyBindingService.GetBindings"/>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	public IReadOnlyList<KeyChord> GetBindings(string commandId)
	{
		ArgumentNullException.ThrowIfNull(commandId);
		return _published.BindingsByCommand.TryGetValue(commandId, out IReadOnlyList<KeyChord>? bindings) ? bindings : [];
	}

	/// <inheritdoc cref="IKeyBindingService.GetShortcutText"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> or <paramref name="fallbackText"/> is <see langword="null"/>.
	/// </exception>
	public string GetShortcutText(string commandId, string fallbackText = "")
	{
		ArgumentNullException.ThrowIfNull(commandId);
		ArgumentNullException.ThrowIfNull(fallbackText);

		// The text is precomputed into the published snapshot, so a read neither reruns the formatter nor
		// rebuilds the join; a command without a dispatching binding falls back.
		PublishedSnapshot published = _published;

		return published.ShortcutTextByCommand.TryGetValue(commandId, out string? shortcutText) ? shortcutText : fallbackText;
	}

	/// <inheritdoc cref="IKeyBindingService.Validate(string, System.Collections.Generic.IReadOnlyList{KeyChord}, KeyBindingConflictPolicy)"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> or <paramref name="bindings"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="bindings"/> contains an uninitialized key chord,
	/// or <paramref name="conflictPolicy"/> is not a defined policy value.
	/// </exception>
	public KeyBindingOutcome Validate(
		string commandId,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy = KeyBindingConflictPolicy.Reject
	)
	{
		return ValidateDetailed(commandId, bindings, conflictPolicy).Outcome;
	}

	/// <inheritdoc cref="IKeyBindingService.ValidateDetailed"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> or <paramref name="bindings"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="bindings"/> contains an uninitialized key chord,
	/// or <paramref name="conflictPolicy"/> is not a defined policy value.
	/// </exception>
	public KeyBindingValidationResult ValidateDetailed(
		string commandId,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy = KeyBindingConflictPolicy.Reject
	)
	{
		ArgumentNullException.ThrowIfNull(commandId);
		ArgumentNullException.ThrowIfNull(bindings);

		ValidateProposal(bindings, conflictPolicy);

		KeyBindingOverrides? candidate = PlanApply(
			commandId,
			bindings,
			conflictPolicy,
			outcome: out KeyBindingOutcome planOutcome,
			out string? conflictingCommandId,
			out KeyChord? conflictingChord
		);

		if (candidate is null)
			return new KeyBindingValidationResult(planOutcome, conflictingCommandId, conflictingChord);

		return TryAnalyzeCandidate(candidate, out _, out KeyBindingOutcome candidateOutcome)
			? new KeyBindingValidationResult(KeyBindingOutcome.Succeeded)
			: new KeyBindingValidationResult(candidateOutcome);
	}

	/// <inheritdoc cref="IKeyBindingService.ApplyAsync"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> or <paramref name="bindings"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="bindings"/> contains an uninitialized key chord,
	/// or <paramref name="conflictPolicy"/> is not a defined policy value.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The accepted binding set cannot produce a consistent runtime state.
	/// </exception>
	public Task<KeyBindingOutcome> ApplyAsync(
		string commandId,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy = KeyBindingConflictPolicy.Reject,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(commandId);
		ArgumentNullException.ThrowIfNull(bindings);

		ValidateProposal(bindings, conflictPolicy);

		return RunExclusiveAsync(
			operationAsync: token =>
			{
				KeyBindingOverrides? candidate = PlanApply(commandId, bindings, conflictPolicy, outcome: out KeyBindingOutcome planOutcome);

				return candidate is null
					? Task.FromResult(planOutcome)
					: CommitAsync(snapshot: candidate, commandId, cancellationToken: token, skipIfUnchanged: _suppressUnchangedApply);
			},

			cancellationToken
		);
	}

	/// <summary>
	/// Plans the override state an <see cref="ApplyAsync"/> or
	/// <see cref="IKeyBindingService.Validate(string, System.Collections.Generic.IReadOnlyList{KeyChord}, KeyBindingConflictPolicy)"/>
	/// operation would produce, or the outcome that refuses the proposal.
	/// </summary>
	/// <returns>
	/// The candidate state, or <see langword="null"/> when the proposal is refused and <paramref name="outcome"/>
	/// carries the reason.
	/// </returns>
	/// <remarks>
	/// The conflict analysis and the candidate
	/// construction are shared by <see cref="Validate"/> and <see cref="ApplyAsync"/>, so a dry run cannot disagree
	/// with what <see cref="ApplyAsync"/> does. The candidate is built from clones, so the runtime state
	/// and the overrides store never share mutable entries.
	/// </remarks>
	private KeyBindingOverrides? PlanApply(
		string commandId,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy,
		out KeyBindingOutcome outcome
	)
	{
		return PlanApply(commandId, bindings, conflictPolicy, out outcome, conflictingCommandId: out _, conflictingChord: out _);
	}

	/// <inheritdoc cref="PlanApply(string, IReadOnlyList{KeyChord}, KeyBindingConflictPolicy, out KeyBindingOutcome)"/>
	/// <param name="commandId">The id of the command to rebind.</param>
	/// <param name="bindings">The proposed binding set.</param>
	/// <param name="conflictPolicy">The policy that controls how chords owned by other commands are treated.</param>
	/// <param name="outcome">Receives the outcome that refuses the proposal.</param>
	/// <param name="conflictingCommandId">
	/// Receives the command that owns the refused chord, when a command does.
	/// </param>
	/// <param name="conflictingChord">
	/// Receives the refused chord, when <paramref name="conflictingCommandId"/> is set.
	/// </param>
	private KeyBindingOverrides? PlanApply(
		string commandId,
		IReadOnlyList<KeyChord> bindings,
		KeyBindingConflictPolicy conflictPolicy,
		out KeyBindingOutcome outcome,
		out string? conflictingCommandId,
		out KeyChord? conflictingChord
	)
	{
		conflictingCommandId = null;
		conflictingChord = null;

		if (!TryValidateCommandState(commandId, bindings, out KeyBindingDescriptor? descriptor, failure: out outcome))
			return null;

		PublishedSnapshot published = _published;

		outcome = _conflictDetector.Analyze(
			descriptor,
			bindings,
			conflictPolicy,
			published,
			Layout,
			out Dictionary<string, List<KeyChord>> conflictsByOwner,
			out conflictingCommandId,
			out conflictingChord
		);

		if (outcome != KeyBindingOutcome.Succeeded)
			return null;

		KeyBindingOverrides candidate = _appliedOverrides.CloneWithout(descriptor.CommandId);
		candidate.Entries.Add(KeyBindingOverrideCodec.CreateEntry(descriptor.CommandId, bindings));

		foreach ((string owner, List<KeyChord> ownerConflicts) in conflictsByOwner)
		{
			if (!_catalog.TryGetDescriptor(owner, out KeyBindingDescriptor? ownerDescriptor))
				continue;

			candidate.RemoveChords(ownerDescriptor.CommandId, ownerConflicts, _overrideCodec);

			// The proposal shadows a catalog default only when it spells the chord as the owner does. A chord that the layout makes collide, such as
			// Control+W against Control+[Z], is no shadow, so the owner gives it up through an entry of its own.
			if (ownerConflicts.Exists(chord => !bindings.Contains(chord)))
			{
				candidate.ReplaceWithout(
					ownerDescriptor.CommandId,
					published.BindingsByCommand[owner].Where(chord => !ownerConflicts.Contains(chord))
				);
			}
		}

		return candidate;
	}

	/// <inheritdoc cref="IKeyBindingService.ResetAsync"/>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The resulting binding set cannot produce a consistent runtime state.
	/// </exception>
	public Task<KeyBindingOutcome> ResetAsync(string commandId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(commandId);

		return RunExclusiveAsync(
			operationAsync: token =>
			{
				if (!_catalog.TryGetDescriptor(commandId, out KeyBindingDescriptor? descriptor))
					return Task.FromResult(KeyBindingOutcome.UnknownCommand);

				if (_appliedOverrides.Find(descriptor.CommandId) is null)
					return Task.FromResult(KeyBindingOutcome.Succeeded);

				return CommitAsync(_appliedOverrides.CloneWithout(descriptor.CommandId), commandId, token);
			},

			cancellationToken
		);
	}

	/// <inheritdoc cref="IKeyBindingService.ResetAllAsync"/>
	public Task<KeyBindingOutcome> ResetAllAsync(CancellationToken cancellationToken = default)
	{
		return RunExclusiveAsync(
			operationAsync: token =>
			{
				// Every cataloged override is already cleared when only preserved entries remain, so nothing is
				// persisted and the notification is not raised.
				if (!_appliedOverrides.Entries.Exists(entry => _catalogCommandIds.Contains(entry.CommandId)))
					return Task.FromResult(KeyBindingOutcome.Succeeded);

				// Every cataloged override is dropped while entries for commands the catalog does not contain are preserved, as
				// IKeyBindingService guarantees for every written snapshot.
				KeyBindingOverrides snapshot = _appliedOverrides.CloneWhere(entry => !_catalogCommandIds.Contains(entry.CommandId));

				return CommitAsync(snapshot, commandId: null, cancellationToken: token, targetsAllCommands: true);
			},

			cancellationToken
		);
	}

	/// <inheritdoc cref="IKeyBindingService.GetLayoutCollisions"/>
	public IReadOnlyList<KeyBindingLayoutCollision> GetLayoutCollisions() => KeyBindingConflictDetector.FindLayoutCollisions(_published, Layout);

	/// <summary>
	/// Builds the shortcut text again for the layout that is active now and tells every subscriber
	/// that the bindings changed.
	/// </summary>
	/// <remarks>
	/// The change runs as a mutation, one at a time with the others, and touches neither the overrides nor the store:
	/// the stored bindings keep their kind, and only what they show depends on the layout. The source raises its event
	/// on any thread, so the work is not awaited, and a fault is logged.
	/// </remarks>
	internal void HandleLayoutChanged()
	{
		_ = RunExclusiveAsync(
			operationAsync: _ =>
			{
				try
				{
					_published = _published.WithShortcutText(_displayTextFormatter, Layout);
					RaiseBindingsChanged(new BindingsChangedEventArgs(commandId: null, affectsAllCommands: true));
				}
				catch (Exception exception)
				{
					// The formatter and the handlers of the event belong to the host, and nothing awaits this background work, so a fault is logged and not rethrown.
					LogLayoutChangeNotApplied(_logger, exception);
				}

				return Task.FromResult(KeyBindingOutcome.Succeeded);
			},

			CancellationToken.None
		);
	}

	/// <inheritdoc cref="IKeyBindingService.ReloadAsync"/>
	/// <exception cref="InvalidOperationException">The store returned <see langword="null"/>.</exception>
	/// <remarks>
	/// The reload runs as a mutation, one at a time with the others. The loaded document
	/// is checked as <see cref="Create"/> checks it, and a document that fails the check leaves the applied overrides,
	/// the published maps and the store as they were. The store is not written: the document it returned
	/// is the one the service now holds.
	/// </remarks>
	public Task<KeyBindingOutcome> ReloadAsync(CancellationToken cancellationToken = default)
	{
		return RunExclusiveAsync(
			operationAsync: async token =>
			{
				KeyBindingOverrides loaded;

				try
				{
					loaded =
						await _overridesStore.LoadAsync(token).ConfigureAwait(false)
						?? throw new InvalidOperationException("The overrides store must return a non-null instance.");
				}
				catch (OperationCanceledException) when (token.IsCancellationRequested)
				{
					return KeyBindingOutcome.Canceled;
				}
				catch (InvalidDataException exception)
				{
					LogOverridesRefused(_logger, exception.Message);
					return KeyBindingOutcome.InvalidOverrides;
				}

				if (!TryBuildMaps(loaded, out KeyBindingOverrides? current, out PublishedSnapshot? maps, out string? refusal))
				{
					LogOverridesRefused(_logger, refusal);
					return KeyBindingOutcome.InvalidOverrides;
				}

				LogUnknownOverrideEntries(current);

				_appliedOverrides = CloneAtCurrentVersion(current);
				_published = maps.WithShortcutText(_displayTextFormatter, Layout);

				RaiseBindingsChanged(new BindingsChangedEventArgs(commandId: null, affectsAllCommands: true));

				return KeyBindingOutcome.Succeeded;
			},

			cancellationToken
		);
	}

	/// <summary>
	/// Checks a document and builds its maps, or says why the document cannot be applied: a hole in the document graph, a
	/// schema version that is not read, or a claim that the catalog refuses.
	/// </summary>
	private bool TryBuildMaps(
		KeyBindingOverrides document,
		[NotNullWhen(true)] out KeyBindingOverrides? current,
		[NotNullWhen(true)] out PublishedSnapshot? maps,
		[NotNullWhen(false)] out string? refusal
	)
	{
		current = null;
		maps = null;

		try
		{
			KeyBindingOverrideValidation.Validate(document);
		}
		catch (InvalidDataException exception)
		{
			refusal = exception.Message;
			return false;
		}

		if (!KeyBindingOverrides.IsReadableVersion(document.Version))
		{
			refusal =
				$"The overrides use schema version {document.Version}, but this package reads only version {KeyBindingOverrides.CurrentVersion} and the version before it.";

			return false;
		}

		KeyBindingOverrides read = ToCurrentIds(ReadFlagNumbers(document));

		KeyBindingMapBuilder.MapBuildResult buildResult = _mapBuilder.Build(read, logDiagnostics: true);

		if (!buildResult.Succeeded)
		{
			refusal = buildResult.Reason;
			return false;
		}

		current = read;
		maps = buildResult.Maps;
		refusal = null;

		return true;
	}

	/// <summary>
	/// Returns the document with the flag numbers of its strokes as names when it is of the version before the names,
	/// and the document itself otherwise, so the codec reads names only.
	/// </summary>
	private static KeyBindingOverrides ReadFlagNumbers(KeyBindingOverrides document)
	{
		if (document.Version == KeyBindingOverrides.CurrentVersion)
			return document;

		KeyBindingOverrides named = document.Clone();
		named.NormalizeModifiers();

		return named;
	}

	/// <summary>
	/// Copies the overrides at the current schema version, so a document of the version before it is held and written
	/// as the current one.
	/// </summary>
	private static KeyBindingOverrides CloneAtCurrentVersion(KeyBindingOverrides overrides)
	{
		KeyBindingOverrides clone = overrides.Clone();
		clone.Version = KeyBindingOverrides.CurrentVersion;

		return clone;
	}

	/// <summary>
	/// Maps the entries a user saved under a former id of a command to the entries of its current id.
	/// </summary>
	private KeyBindingOverrides ToCurrentIds(KeyBindingOverrides overrides) =>
		_catalog.HasFormerCommandIds ? overrides.CloneWithCurrentIds(_catalog) : overrides;

	/// <summary>
	/// Runs a mutation once no other mutation runs, or reports <see cref="KeyBindingOutcome.Canceled"/> when the token
	/// is canceled first.
	/// </summary>
	private async Task<KeyBindingOutcome> RunExclusiveAsync(
		Func<CancellationToken, Task<KeyBindingOutcome>> operationAsync,
		CancellationToken cancellationToken
	)
	{
		try
		{
			await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return KeyBindingOutcome.Canceled;
		}

		try
		{
			return await operationAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_mutationGate.Release();
		}
	}

	private static void ValidateProposal(IReadOnlyList<KeyChord> bindings, KeyBindingConflictPolicy conflictPolicy)
	{
		foreach (KeyChord binding in bindings)
		{
			if (!binding.IsInitialized)
				throw new ArgumentException("The proposed binding set contains an uninitialized key chord.", nameof(bindings));
		}

		if (!Enum.IsDefined<KeyBindingConflictPolicy>(conflictPolicy))
			throw new ArgumentException("The conflict policy must be a defined value.", nameof(conflictPolicy));
	}

	/// <summary>
	/// Validates the command's remapping policy and the proposed set itself, without inspecting the current bindings
	/// of other commands.
	/// </summary>
	private bool TryValidateCommandState(
		string commandId,
		IReadOnlyList<KeyChord> bindings,
		[NotNullWhen(true)] out KeyBindingDescriptor? descriptor,
		out KeyBindingOutcome failure
	)
	{
		failure = KeyBindingOutcome.Succeeded;

		if (!_catalog.TryGetDescriptor(commandId, out descriptor))
		{
			failure = KeyBindingOutcome.UnknownCommand;
			return false;
		}

		if (descriptor.RemappingPolicy == KeyBindingRemappingPolicy.HostReserved)
		{
			failure = KeyBindingOutcome.HostReservedCommand;
			return false;
		}

		if (descriptor.RemappingPolicy != KeyBindingRemappingPolicy.Remappable)
		{
			failure = KeyBindingOutcome.HostManagedCommand;
			return false;
		}

		var seen = new HashSet<KeyChord>();

		foreach (KeyChord binding in bindings)
		{
			if (!seen.Add(binding))
			{
				failure = KeyBindingOutcome.DuplicateInCommand;
				return false;
			}
		}

		return true;
	}

	/// <summary>Logs one diagnostic per override entry whose command id is not cataloged.</summary>
	private void LogUnknownOverrideEntries(KeyBindingOverrides overrides)
	{
		foreach (KeyBindingOverrideEntry entry in overrides.Entries)
		{
			if (!_catalogCommandIds.Contains(entry.CommandId))
				LogUnknownOverrideCommand(_logger, entry.CommandId);
		}
	}

	/// <summary>Persists a candidate override snapshot and publishes its runtime maps.</summary>
	/// <param name="snapshot">The candidate override state to persist and publish.</param>
	/// <param name="commandId">
	/// The id of the command the operation targets; <see langword="null"/> when <paramref name="targetsAllCommands"/>
	/// is <see langword="true"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the save.</param>
	/// <param name="targetsAllCommands">
	/// <see langword="true"/> for an operation that targets no single command, so the <see cref="BindingsChanged"/>
	/// notification always sets <see cref="BindingsChangedEventArgs.AffectsAllCommands"/>.
	/// </param>
	/// <param name="skipIfUnchanged">
	/// <see langword="true"/> to return <see cref="KeyBindingOutcome.Succeeded"/> without a save and a notification
	/// when the candidate dispatches the bindings that already dispatch.
	/// </param>
	/// <remarks>
	/// Everything that can fail - the display text formatter, which a host supplies,
	/// and the store - runs before any state is committed, so a store that reports failure leaves the applied
	/// and published states unchanged. The store receives its own copy of the candidate, and the applied state
	/// is another copy, so a store that mutates its argument cannot change the runtime state.
	/// </remarks>
	private async Task<KeyBindingOutcome> CommitAsync(
		KeyBindingOverrides snapshot,
		string? commandId,
		CancellationToken cancellationToken,
		bool targetsAllCommands = false,
		bool skipIfUnchanged = false
	)
	{
		// The service writes only CurrentVersion, so stamping it here keeps every persisted snapshot at the current schema version.
		snapshot.Version = KeyBindingOverrides.CurrentVersion;

		if (!TryAnalyzeCandidate(snapshot, out PublishedSnapshot? maps, out KeyBindingOutcome outcome))
			return outcome;

		// A set that changes no binding writes no override entry and raises nothing, which is what keeps a binding loop from rewriting the document.
		if (skipIfUnchanged && _published.HasSameBindingsAs(maps))
			return KeyBindingOutcome.Succeeded;

		KeyBindingOverrides persisted = snapshot.Clone();
		PublishedSnapshot published = maps.WithShortcutText(_displayTextFormatter, Layout);

		try
		{
			if (!await _overridesStore.SaveAsync(persisted, cancellationToken).ConfigureAwait(false))
				return KeyBindingOutcome.PersistenceFailed;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return KeyBindingOutcome.Canceled;
		}

		bool affectsAllCommands = targetsAllCommands || commandId is null || _published.DiffersForCommandsOtherThan(published, commandId);

		_appliedOverrides = snapshot.Clone();
		_published = published;

		RaiseBindingsChanged(new BindingsChangedEventArgs(affectsAllCommands ? null : commandId, affectsAllCommands));

		return KeyBindingOutcome.Succeeded;
	}

	/// <summary>
	/// Raises <see cref="BindingsChanged"/> on the thread that completes the mutation, or posts it to the dispatcher
	/// of the options.
	/// </summary>
	private void RaiseBindingsChanged(BindingsChangedEventArgs args)
	{
		if (_dispatcher is { } dispatcher)
			dispatcher.Post(() => BindingsChanged?.Invoke(this, args));
		else
			BindingsChanged?.Invoke(this, args);
	}

	/// <summary>
	/// Determines whether a candidate override state can be published, and returns the maps to publish.
	/// </summary>
	/// <param name="candidate">The candidate state a mutation would persist.</param>
	/// <param name="maps">Receives the runtime maps when the candidate is consistent.</param>
	/// <param name="outcome">Receives the failure outcome when the candidate is not consistent.</param>
	/// <returns><see langword="true"/> when the candidate is consistent; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="InvalidOperationException">The candidate has two entries for one command id.</exception>
	/// <remarks>
	/// A failure a mutation can reach through its own effect on another command is returned as an outcome;
	/// a duplicate entry is the one failure no operation can produce, so it throws. A claim the candidate introduces
	/// must also not collide with a preserved override entry.
	/// </remarks>
	private bool TryAnalyzeCandidate(KeyBindingOverrides candidate, [NotNullWhen(true)] out PublishedSnapshot? maps, out KeyBindingOutcome outcome)
	{
		maps = null;
		outcome = KeyBindingOutcome.Succeeded;

		KeyBindingMapBuilder.MapBuildResult buildResult = _mapBuilder.Build(candidate, logDiagnostics: false);

		if (!buildResult.Succeeded)
		{
			// A duplicate entry is the only failure no operation can produce, so it is an invariant
			// violation; every other failure is a state a mutation can reach through its own effect on
			// another command.
			if (buildResult.IsDuplicateEntryFailure)
				throw new InvalidOperationException(buildResult.Reason);

			outcome = buildResult.IsPrefixConflictFailure ? KeyBindingOutcome.PrefixConflict : KeyBindingOutcome.Conflict;
			return false;
		}

		maps = buildResult.Maps;

		if (_conflictDetector.CollidesWithPreservedEntry(maps, _appliedOverrides, _published))
		{
			outcome = KeyBindingOutcome.Conflict;
			return false;
		}

		return true;
	}
}
