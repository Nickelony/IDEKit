using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.Undo.Commands;

/// <summary>
/// Creates the undo and redo commands over the active history of a tracker, and the two ways past a refused undo, for the
/// host to add to its catalog, and supplies the undo group of a command run and the undo step of a batch.
/// </summary>
/// <remarks>
/// <para>
/// The commands read the history that <see cref="UndoTracker.ActiveHistory"/> names, which the host sets as the focus
/// moves. Their availability follows <see cref="UndoHistory.CanUndo"/> and <see cref="UndoHistory.CanRedo"/>, and their
/// titles name the next step, such as "Undo Rename symbol". With <see cref="UndoCommandOptions.ResolveAuthor"/>, all of it
/// follows the steps of whoever runs the command.
/// </para>
/// <para>
/// The availability is for the surfaces, which dim a menu item with nothing to undo or with a step that
/// <see cref="UndoHistory.BlockUndo"/> holds, and show the reason. A run always starts and answers
/// <see cref="UndoOutcome.NothingToApply"/> or <see cref="UndoOutcome.Refused"/> then.
/// </para>
/// <para>
/// A history raises <see cref="UndoHistory.Changed"/> for every keystroke, so the set tells the runner once for each turn
/// of the dispatcher of the options, and the runner then reads the titles and the availability again.
/// <see cref="BeginGroup"/> is the function to pass as <see cref="CommandRunnerOptions.BeginUndoGroup"/>,
/// <see cref="BeginBatch"/> the one to pass as <see cref="CommandRunnerOptions.BeginBatchUndo"/>, and <see cref="Attach"/>
/// connects the runner once it exists, because a set with no runner tells nobody, so the titles and the availability never
/// refresh.
/// </para>
/// </remarks>
public sealed class UndoCommandSet : IDisposable
{
	private const string UndoId = "edit.undo";
	private const string RedoId = "edit.redo";
	private const string UndoHereOnlyId = "edit.undoHereOnly";
	private const string DiscardStepId = "edit.discardStep";

	private readonly UndoTracker _tracker;
	private readonly UndoCommandOptions _options;
	private readonly object _syncRoot = new();

	private CommandRunner? _runner;
	private UndoHistory? _watched;

	// The step whose undo was refused last, until something changes what the commands undo next in its history.
	private volatile UndoStep? _refused;

	private bool _isNotificationPending;
	private bool _isDisposed;

	/// <summary>Creates the undo and redo commands over the active history of the tracker.</summary>
	/// <param name="tracker">The tracker whose active history the commands undo and redo in.</param>
	/// <param name="options">
	/// The dispatcher, the author and what runs before an undo, or <see langword="null"/> for
	/// <see cref="UndoCommandOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="tracker"/> is <see langword="null"/>.</exception>
	public UndoCommandSet(UndoTracker tracker, UndoCommandOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(tracker);

		_tracker = tracker;
		_options = options ?? UndoCommandOptions.Default;

		Commands = [CreateCommand(redo: false), CreateCommand(redo: true)];
		RefusalCommands = [CreateUndoHereOnlyCommand(), CreateDiscardStepCommand()];

		_tracker.ActiveHistoryChanged += HandleActiveHistoryChanged;
		_tracker.RunCompleted += HandleRunCompleted;
		WatchActiveHistory();
	}

	/// <summary>The id of the undo command, which is <c>edit.undo</c>.</summary>
	public static string UndoCommandId => UndoId;

	/// <summary>The id of the redo command, which is <c>edit.redo</c>.</summary>
	public static string RedoCommandId => RedoId;

	/// <summary>The id of the command that undoes a refused step in this history alone, which is <c>edit.undoHereOnly</c>.</summary>
	public static string UndoHereOnlyCommandId => UndoHereOnlyId;

	/// <summary>The id of the command that gives a refused step up, which is <c>edit.discardStep</c>.</summary>
	public static string DiscardStepCommandId => DiscardStepId;

	/// <summary>The undo and redo commands, which the host adds to its catalog and places in its menus.</summary>
	public IReadOnlyList<CommandDescriptor> Commands { get; }

	/// <summary>
	/// The two ways past a step that an undo refused, which a host adds to its catalog beside <see cref="Commands"/> when it
	/// wants to offer them: undo the step in this history only, and discard it.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Both are available once an undo of the next step was refused in the active history, whatever the reason was, because a
	/// step that is refused each time would hold up every older one for good. The refusal counts whoever asked for the undo,
	/// such as the key of an editor.
	/// </para>
	/// <para>
	/// The set remembers the last refusal of the tracker alone, and forgets it once a step changes that the commands could
	/// undo next in that history. With <see cref="UndoCommandOptions.ResolveAuthor"/> these are the steps of the authors of
	/// the refused one. The other histories of the step offer nothing until an undo is refused there as well.
	/// </para>
	/// <para>
	/// The first calls <see cref="UndoHistory.UndoHereOnlyAsync"/> and answers in data as the undo does, a second refusal
	/// included. The second calls <see cref="UndoHistory.Discard"/>, which drops the step without running it, and the older
	/// steps that it lies over with it. It asks nothing, so a host that wants a confirmation runs it from a command of its
	/// own.
	/// </para>
	/// </remarks>
	public IReadOnlyList<CommandDescriptor> RefusalCommands { get; }

	/// <summary>Opens the undo group of a command run, or none for the commands of this set.</summary>
	/// <param name="descriptor">The command that starts to run.</param>
	/// <returns>
	/// The group, which the runner disposes once the handler ended; or <see langword="null"/> for the
	/// commands of this set.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Pass it as <see cref="CommandRunnerOptions.BeginUndoGroup"/>. The group is named by the title of the command
	/// without a trailing ellipsis, or by its id when it has no title, and it belongs to the author that
	/// <see cref="UndoCommandOptions.ResolveAuthor"/> names.
	/// </para>
	/// <para>
	/// It opens the group of a run, so every entry recorded in the run joins one step, and it opts the
	/// commands of this set out so they record nothing. The commands answer in data: an applied, refused or empty undo comes
	/// back as the answer, a canceled one ends the run as canceled, and a failed one throws, so the run ends as failed.
	/// </para>
	/// </remarks>
	public UndoGroup? BeginGroup(CommandDescriptor descriptor)
	{
		ArgumentNullException.ThrowIfNull(descriptor);
		return IsUndoCommand(descriptor) ? null : BeginStep(DescribeStep(descriptor));
	}

	/// <summary>Opens the undo step of a batch of command runs, which the runner keeps or takes back as one.</summary>
	/// <param name="title">The name of the step, which the runner derives from the batch.</param>
	/// <returns>
	/// The step; or <see langword="null"/> inside an open group of the same author, because an outer call owns that step and
	/// the batch could not take back its own part of it. Inside a group of someone else, the batch is a step of its own.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="title"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// Pass it as <see cref="CommandRunnerOptions.BeginBatchUndo"/>. The runs of the batch open their groups through
	/// <see cref="BeginGroup"/>, which join this one, so the batch is one step. An undo or a redo command opts out of the
	/// group, so a batch that holds one ends before it runs.
	/// </remarks>
	public ICommandUndoHandle? BeginBatch(string title)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);
		return Wrap(BeginStep(title));
	}

	/// <summary>
	/// Connects the runner that tells the surfaces to read the titles and the availability of the commands again.
	/// </summary>
	/// <param name="runner">The runner of the catalog that holds <see cref="Commands"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
	public void Attach(CommandRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);

		lock (_syncRoot)
			_runner = runner;
	}

	/// <summary>
	/// Tells the surfaces to read the titles and the availability of the commands again, for a change that the history
	/// does not report.
	/// </summary>
	/// <remarks>
	/// The set follows the active history itself. A host calls this when the answer of
	/// <see cref="UndoCommandOptions.HasPendingChanges"/> or of <see cref="UndoCommandOptions.ResolveAuthor"/> changed. The
	/// calls of one turn of the dispatcher make one notification, and a call with no attached runner does nothing.
	/// </remarks>
	public void RaiseCommandStateChanged() => ScheduleNotification();

	/// <summary>
	/// Disconnects the commands from the tracker and the runner, after which they raise no notification.
	/// </summary>
	public void Dispose()
	{
		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			_isDisposed = true;
			_runner = null;
		}

		_tracker.ActiveHistoryChanged -= HandleActiveHistoryChanged;
		_tracker.RunCompleted -= HandleRunCompleted;
		WatchActiveHistory();
		Remember(refused: null);
	}

	// A nested handle cannot take back its part of the step that an outer call keeps, so the batch does not start.
	private static UndoGroupCommandHandle? Wrap(UndoGroup group)
	{
		if (!group.IsNested)
			return new UndoGroupCommandHandle(group);

		group.Dispose();
		return null;
	}

	private static bool IsUndoCommand(CommandDescriptor descriptor) => descriptor.Id is UndoId or RedoId or UndoHereOnlyId or DiscardStepId;

	// A command that asks for more input ends its title in an ellipsis, which names no part of what the step did.
	private static string DescribeStep(CommandDescriptor descriptor)
	{
		string title = descriptor.Title ?? descriptor.Id;
		string trimmed = title.TrimEnd('.', '…', ' ');

		return trimmed.Length > 0 ? trimmed : title;
	}

	private UndoGroup BeginStep(string title) => _tracker.BeginGroup(title, _options.ResolveAuthor?.Invoke());

	private CommandDescriptor CreateCommand(bool redo)
	{
		string verb = redo ? "Redo" : "Undo";

		return CommandDescriptor
			.Create<UndoCommandResult>(redo ? RedoId : UndoId, CommandKind.Action, (_, cancellationToken) => RunAsync(redo, cancellationToken))
			.WithTitle(verb)
			.WithCategory("Edit")
			.WithDescription(
				$"{verb}es {(_options.ResolveAuthor is null ? "the" : "your")} newest step of the history that has the focus, such as the last edit or a "
					+ "rename across files, and answers how it ended: Applied, Refused with the reason when the files moved on or another change lies in "
					+ "the way, or NothingToApply. When the change in the way is still in progress, the same call can succeed once it ended. "
					+ "When the answer is permanent, it never does."
			)
			.WithAvailability(() => ExplainUnavailable(redo))
			.WithAnswerWhenUnavailable()
			.WithContextTitle(() => !HasPendingChanges() && FindNext(redo) is { } next ? $"{verb} {next.Description}" : null);
	}

	private CommandDescriptor CreateUndoHereOnlyCommand()
	{
		return CommandDescriptor
			.Create<UndoCommandResult>(UndoHereOnlyId, CommandKind.Action, (_, cancellationToken) => UndoHereOnlyAsync(cancellationToken))
			.WithTitle("Undo here only")
			.WithCategory("Edit")
			.WithDescription(
				"Undoes the part of the newest step that belongs to the history that has the focus, after an undo of the whole step was refused, "
					+ "and answers how it ended as the undo does. The rest stays as a step of the other histories. A change that ties this history to "
					+ "another one cannot be cut, so such a step is refused again."
			)
			.WithAvailability(ExplainNotRefused)
			.WithContextTitle(() => FindRefused() is { } refused ? $"Undo {refused.Description} here only" : null);
	}

	private CommandDescriptor CreateDiscardStepCommand()
	{
		return CommandDescriptor
			.CreateWithoutResult(
				DiscardStepId,
				CommandKind.Action,

				(_, _) =>
				{
					UndoStep refused = RequireRefused();

					refused.History.Discard(refused, $"the discarded step '{refused.Description}'");
					return Task.CompletedTask;
				}
			)
			.WithTitle("Discard the refused step")
			.WithCategory("Edit")
			.WithDescription(
				"Gives up the undo of the newest step of the history that has the focus, after it was refused. The documents stay as they are. "
					+ "The older steps that it lies over leave with it, because they were made for the state that it changed, and nothing brings any of them back."
			)
			.WithAvailability(ExplainNotRefused)
			.WithContextTitle(() => FindRefused() is { } refused ? $"Discard {refused.Description}" : null);
	}

	private string? ExplainNotRefused()
	{
		if (FindRefused() is not null)
			return null;

		return FindNext(redo: false) is null ? DescribeNothing(redo: false) : "No undo of the newest step was refused.";
	}

	// What the host holds back becomes the newest step first, and nothing refused that one.
	private UndoStep? FindRefused() => !HasPendingChanges() && FindNext(redo: false) is { } next && next == _refused ? next : null;

	// The step can leave between the check of the availability and the run.
	private UndoStep RequireRefused() => FindRefused() ?? throw new CommandUnavailableException(ExplainNotRefused() ?? DescribeNothing(redo: false));

	private string? ExplainUnavailable(bool redo)
	{
		if (HasPendingChanges())
			return redo ? DescribeNothing(redo) : null;

		if (FindNext(redo) is not { } next)
			return DescribeNothing(redo);

		// A step can lose its block between the two questions, and then nothing holds it any more.
		return CanRun(redo) || next.FindBlockingStep() is not { IsInProgress: true } blocking ? null : $"'{blocking.Description}' is still going on.";
	}

	private static string DescribeNothing(bool redo) => redo ? "Nothing to redo." : "Nothing to undo.";

	// What the host holds back is recorded before the run, where it is the next step to undo and ends the redo list.
	private bool HasPendingChanges() => _tracker.ActiveHistory is { } history && _options.HasPendingChanges?.Invoke(history) == true;

	// A history answers no while the host blocks its next step, which a menu shows for as long as that takes.
	private bool CanRun(bool redo)
	{
		if (_tracker.ActiveHistory is not { } history)
			return false;

		if (_options.ResolveAuthor is not { } resolveAuthor)
			return redo ? history.CanRedo : history.CanUndo;

		UndoAuthorHistory own = history.ForAuthor(resolveAuthor());
		return redo ? own.CanRedo : own.CanUndo;
	}

	private UndoStep? FindNext(bool redo)
	{
		if (_tracker.ActiveHistory is not { } history)
			return null;

		if (_options.ResolveAuthor is not { } resolveAuthor)
			return redo ? history.NextRedo : history.NextUndo;

		UndoAuthorHistory own = history.ForAuthor(resolveAuthor());
		return redo ? own.NextRedo : own.NextUndo;
	}

	private Task<UndoCommandResult> RunAsync(bool redo, CancellationToken cancellationToken)
	{
		// The author is the one of the call, whoever is the current one once the preparation ended.
		return _tracker.ActiveHistory is { } history
			? RunAsync(history, ChooseRun(history, redo), cancellationToken)
			: Task.FromResult(new UndoCommandResult(UndoOutcome.NothingToApply, Description: null, DescribeNothing(redo)));
	}

	private Task<UndoCommandResult> UndoHereOnlyAsync(CancellationToken cancellationToken)
	{
		UndoStep refused = RequireRefused();
		return RunAsync(refused.History, token => refused.History.UndoHereOnlyAsync(refused, token), cancellationToken);
	}

	private async Task<UndoCommandResult> RunAsync(
		UndoHistory history,
		Func<CancellationToken, ValueTask<UndoResult>> runAsync,
		CancellationToken cancellationToken
	)
	{
		// The entries of a history with no dispatcher run on the thread of the command, so the wait comes back to it.
		if (_options.PrepareAsync is { } prepareAsync)
			await prepareAsync(history, cancellationToken).ConfigureAwait(true);

		UndoResult result = await runAsync(cancellationToken).ConfigureAwait(false);

		return result.Outcome switch
		{
			UndoOutcome.Canceled => throw new OperationCanceledException(cancellationToken),
			UndoOutcome.Failed => throw new InvalidOperationException(result.Message ?? "The undo failed.", result.Exception),

			_ => new UndoCommandResult(result.Outcome, result.Description, result.IsPermanent ? $"{result.Message} The same command is refused again." : result.Message)
			{
				Authors = result.Step?.Authors ?? [],
				BlockingDescription = result.BlockingStep?.Description,
				BlockingAuthors = result.BlockingStep?.Authors ?? [],
				BlockingPlaces = result.BlockingStep?.Places.ToString(),
				IsBlockingInProgress = result.BlockingStep is { IsInProgress: true },
				IsPermanent = result.IsPermanent,
			},
		};
	}

	private Func<CancellationToken, ValueTask<UndoResult>> ChooseRun(UndoHistory history, bool redo)
	{
		if (_options.ResolveAuthor is not { } resolveAuthor)
			return redo ? history.RedoAsync : history.UndoAsync;

		UndoAuthorHistory own = history.ForAuthor(resolveAuthor());
		return redo ? own.RedoAsync : own.UndoAsync;
	}

	private void HandleActiveHistoryChanged(object? sender, EventArgs e)
	{
		WatchActiveHistory();
		ScheduleNotification();
	}

	// A refusal changes no history, so nothing else tells the surfaces.
	private void HandleRunCompleted(object? sender, RunCompletedEventArgs e)
	{
		if (e.IsRedo)
			return;

		if (e.Result is { Outcome: UndoOutcome.Refused, Step: { } refused })
			Remember(refused);

		// Nothing told the set of a step that changed before it listened, so it asks now that it does.
		if (e.IsOutdated)
			Remember(refused: null);

		ScheduleNotification();
	}

	// The discard asks nothing, so the refusal never counts again once another step was the next one, or the step itself changed.
	private void HandleRefusedHistoryStepChanged(object? sender, StepChangedEventArgs e)
	{
		if (_refused is not { } refused || (_options.ResolveAuthor is not null && !e.Step.Authors.Any(refused.Authors.Contains)))
			return;

		Remember(refused: null);

		// The step can change nothing on the lists, as one that is gone at its commit, and then nothing else tells the surfaces.
		ScheduleNotification();
	}

	private void Remember(UndoStep? refused)
	{
		lock (_syncRoot)
		{
			if (_refused is not null)
				_refused.History.StepChanged -= HandleRefusedHistoryStepChanged;

			_refused = _isDisposed ? null : refused;

			if (_refused is not null)
				_refused.History.StepChanged += HandleRefusedHistoryStepChanged;
		}
	}

	private void HandleHistoryChanged(object? sender, EventArgs e) => ScheduleNotification();

	// The active history can change on two threads at once, so it is read under the lock, and the last one to come watches the current one.
	private void WatchActiveHistory()
	{
		lock (_syncRoot)
		{
			if (_watched is not null)
				_watched.Changed -= HandleHistoryChanged;

			_watched = _isDisposed ? null : _tracker.ActiveHistory;

			if (_watched is not null)
				_watched.Changed += HandleHistoryChanged;
		}
	}

	// One notification for each turn of the dispatcher: the titles and the availability are read again from the history when it runs.
	private void ScheduleNotification()
	{
		lock (_syncRoot)
		{
			if (_runner is null || _isNotificationPending || _isDisposed)
				return;

			_isNotificationPending = true;
		}

		if (_options.Dispatcher is { } dispatcher)
			dispatcher.Post(NotifyRunner);
		else
			NotifyRunner();
	}

	private void NotifyRunner()
	{
		CommandRunner? runner;

		lock (_syncRoot)
		{
			_isNotificationPending = false;
			runner = _runner;
		}

		if (runner is null)
			return;

		// A host that offers no way past a refusal leaves those commands out of its catalog.
		foreach (CommandDescriptor command in Commands.Concat(RefusalCommands).Where(command => runner.Catalog.TryGetDescriptor(command.Id, out _)))
			runner.RaiseCommandStateChanged(command.Id);
	}
}
