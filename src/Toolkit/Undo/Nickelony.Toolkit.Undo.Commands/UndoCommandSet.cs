using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.Undo.Commands;

/// <summary>
/// Creates the undo and redo commands over the active history of a tracker, for the host to add to its catalog,
/// and supplies the undo group of a command run and the undo step of a batch.
/// </summary>
/// <remarks>
/// <para>
/// The commands
/// read the history that <see cref="UndoTracker.ActiveHistory"/> names, which the host sets as the focus moves.
/// Their availability follows <see cref="UndoHistory.CanUndo"/> and <see cref="UndoHistory.CanRedo"/>, and their titles
/// name the next step, such as "Undo Rename symbol". With <see cref="UndoCommandOptions.ResolveAuthor"/>, all of it follows
/// the steps of whoever runs the command. A history raises <see cref="UndoHistory.Changed"/>
/// for every keystroke, so the set tells the runner once for each turn of the dispatcher of the options,
/// and the runner then reads the titles and the availability again. <see cref="BeginGroup(CommandDescriptor)"/> is
/// the function to pass as <see cref="CommandRunnerOptions.BeginUndoGroup"/>, <see cref="BeginBatch(string)"/> the one
/// to pass as <see cref="CommandRunnerOptions.BeginBatchUndo"/>, and <see cref="Attach"/> connects the
/// runner once it exists, because a set with no runner tells nobody, so the titles and the availability never refresh.
/// </para>
/// </remarks>
public sealed class UndoCommandSet : IDisposable
{
	private const string UndoId = "edit.undo";
	private const string RedoId = "edit.redo";

	private readonly UndoTracker _tracker;
	private readonly UndoCommandOptions _options;
	private readonly object _syncRoot = new();

	private CommandRunner? _runner;
	private UndoHistory? _watched;

	private bool _isNotificationPending;
	private bool _isDisposed;

	/// <summary>Creates the undo and redo commands over the active history of the tracker.</summary>
	/// <param name="tracker">The tracker whose active history the commands undo and redo in.</param>
	/// <param name="options">
	/// The dispatcher, the author and the runs of an undo and a redo,
	/// or <see langword="null"/> for <see cref="UndoCommandOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="tracker"/> is <see langword="null"/>.</exception>
	public UndoCommandSet(UndoTracker tracker, UndoCommandOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(tracker);

		_tracker = tracker;
		_options = options ?? UndoCommandOptions.Default;

		Commands = [CreateCommand(redo: false), CreateCommand(redo: true)];

		_tracker.ActiveHistoryChanged += HandleActiveHistoryChanged;
		Watch(_tracker.ActiveHistory);
	}

	/// <summary>The id of the undo command, which is <c>edit.undo</c>.</summary>
	public static string UndoCommandId => UndoId;

	/// <summary>The id of the redo command, which is <c>edit.redo</c>.</summary>
	public static string RedoCommandId => RedoId;

	/// <summary>The undo and redo commands, which the host adds to its catalog and places in its menus.</summary>
	public IReadOnlyList<CommandDescriptor> Commands { get; }

	/// <summary>Opens the undo group of a command run, or none for the undo and redo commands.</summary>
	/// <param name="descriptor">The command that starts to run.</param>
	/// <returns>
	/// The group, which the runner disposes once the handler ended; or <see langword="null"/> for the two
	/// undo commands.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Pass it as <see cref="CommandRunnerOptions.BeginUndoGroup"/>. The group is named by the title of the command
	/// without a trailing ellipsis, or by its id when it has no title, and it belongs to the author that
	/// <see cref="UndoCommandOptions.ResolveAuthor"/> names.
	/// </para>
	/// <para>
	/// It opens the group of a run, so every entry recorded in the run joins one step, and it opts the two
	/// undo commands out so they record nothing. The commands answer in data: an applied, refused or empty undo comes
	/// back as the answer, a canceled one ends the run as canceled, and a failed one throws, so the run ends as failed.
	/// </para>
	/// </remarks>
	public UndoGroup? BeginGroup(CommandDescriptor descriptor)
	{
		ArgumentNullException.ThrowIfNull(descriptor);
		return IsUndoCommand(descriptor) ? null : BeginStep(DescribeStep(descriptor));
	}

	/// <summary>
	/// Opens the undo group of a command run as <see cref="BeginGroup(CommandDescriptor)"/> does, for an author that the
	/// caller names.
	/// </summary>
	/// <param name="descriptor">The command that starts to run.</param>
	/// <param name="author">
	/// Who runs the command, which becomes the author of the step, as <see cref="IUndoEntry.Author"/> describes.
	/// </param>
	/// <returns>
	/// The group, which the runner disposes once the handler ended; or <see langword="null"/> for the two
	/// undo commands.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="author"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// It serves a host whose steps name their authors while its undo command takes back the newest step of all. A host
	/// passes a function that calls it as <see cref="CommandRunnerOptions.BeginUndoGroup"/>, such as
	/// <c>descriptor =&gt; commands.BeginGroup(descriptor, currentAuthor)</c>.
	/// </remarks>
	public UndoGroup? BeginGroup(CommandDescriptor descriptor, string author)
	{
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentException.ThrowIfNullOrWhiteSpace(author);

		return IsUndoCommand(descriptor) ? null : _tracker.BeginGroup(DescribeStep(descriptor), author);
	}

	/// <summary>Opens the undo step of a batch of command runs, which the runner keeps or takes back as one.</summary>
	/// <param name="title">The name of the step, which the runner derives from the batch.</param>
	/// <returns>
	/// The step; or <see langword="null"/> when a group is open in the flow already, because an outer call owns that
	/// step and the batch could not take back its own part of it.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="title"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// Pass it as <see cref="CommandRunnerOptions.BeginBatchUndo"/>. The runs of the batch open their groups through
	/// <see cref="BeginGroup(CommandDescriptor)"/>, which join this one, so the batch is one step. An undo or a redo
	/// command opts out of the group, so a batch that holds one ends before it runs.
	/// </remarks>
	public ICommandUndoHandle? BeginBatch(string title)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);
		return Wrap(BeginStep(title));
	}

	/// <summary>
	/// Opens the undo step of a batch as <see cref="BeginBatch(string)"/> does, for an author that the caller names.
	/// </summary>
	/// <param name="title">The name of the step, which the runner derives from the batch.</param>
	/// <param name="author">
	/// Who runs the batch, which becomes the author of the step, as <see cref="IUndoEntry.Author"/> describes.
	/// </param>
	/// <returns>
	/// The step; or <see langword="null"/> when a group is open in the flow already.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="title"/> or <paramref name="author"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// A host passes a function that calls it as <see cref="CommandRunnerOptions.BeginBatchUndo"/>, such as
	/// <c>title =&gt; commands.BeginBatch(title, currentAuthor)</c>.
	/// </remarks>
	public ICommandUndoHandle? BeginBatch(string title, string author)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);
		ArgumentException.ThrowIfNullOrWhiteSpace(author);

		return Wrap(_tracker.BeginGroup(title, author));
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
		Watch(history: null);
	}

	// A nested handle cannot take back its part of the step that an outer call keeps, so the batch does not start.
	private static UndoGroupCommandHandle? Wrap(UndoGroup group)
	{
		if (!group.IsNested)
			return new UndoGroupCommandHandle(group);

		group.Dispose();
		return null;
	}

	private static bool IsUndoCommand(CommandDescriptor descriptor) => descriptor.Id is UndoId or RedoId;

	// A command that asks for more input ends its title in an ellipsis, which names no part of what the step did.
	private static string DescribeStep(CommandDescriptor descriptor)
	{
		string title = descriptor.Title ?? descriptor.Id;
		string trimmed = title.TrimEnd('.', '…', ' ');

		return trimmed.Length > 0 ? trimmed : title;
	}

	private UndoGroup BeginStep(string title) =>
		_options.ResolveAuthor?.Invoke() is { } author ? _tracker.BeginGroup(title, author) : _tracker.BeginGroup(title);

	private CommandDescriptor CreateCommand(bool redo)
	{
		string verb = redo ? "Redo" : "Undo";

		return CommandDescriptor
			.Create<UndoCommandResult>(redo ? RedoId : UndoId, CommandKind.Action, (_, cancellationToken) => RunAsync(redo, cancellationToken))
			.WithTitle(verb)
			.WithCategory("Edit")
			.WithDescription(
				$"{verb}s the newest step of the history that has the focus, such as the last edit or a rename across files, and answers how it ended: "
					+ "Applied, Refused with the reason when the files moved on or a later step lies in the way, or NothingToApply."
			)
			.WithAvailability(() => FindNext(redo) is not null ? null : $"Nothing to {verb.ToLowerInvariant()}")
			.WithContextTitle(() => FindNext(redo) is { } next ? $"{verb} {next.Description}" : null);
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

	private async Task<UndoCommandResult> RunAsync(bool redo, CancellationToken cancellationToken)
	{
		UndoHistory history = _tracker.ActiveHistory ?? throw new CommandUnavailableException($"Nothing to {(redo ? "redo" : "undo")}");

		UndoResult result = redo
			? await (_options.RedoAsync ?? RedoAsync)(history, cancellationToken).ConfigureAwait(false)
			: await (_options.UndoAsync ?? UndoAsync)(history, cancellationToken).ConfigureAwait(false);

		return result.Outcome switch
		{
			UndoOutcome.Canceled => throw new OperationCanceledException(cancellationToken),
			UndoOutcome.Failed => throw new InvalidOperationException(result.Message ?? "The undo failed.", result.Exception),

			_ => new UndoCommandResult(result.Outcome, result.Description, result.Message)
			{
				Authors = result.Authors,
				BlockingDescription = result.BlockingStep?.Description,
				BlockingAuthors = result.BlockingStep?.Authors ?? [],
			},
		};
	}

	private ValueTask<UndoResult> UndoAsync(UndoHistory history, CancellationToken cancellationToken) =>
		_options.ResolveAuthor is { } resolveAuthor ? history.ForAuthor(resolveAuthor()).UndoAsync(cancellationToken) : history.UndoAsync(cancellationToken);

	private ValueTask<UndoResult> RedoAsync(UndoHistory history, CancellationToken cancellationToken) =>
		_options.ResolveAuthor is { } resolveAuthor ? history.ForAuthor(resolveAuthor()).RedoAsync(cancellationToken) : history.RedoAsync(cancellationToken);

	private void HandleActiveHistoryChanged(object? sender, EventArgs e)
	{
		Watch(_tracker.ActiveHistory);
		ScheduleNotification();
	}

	private void HandleHistoryChanged(object? sender, EventArgs e) => ScheduleNotification();

	private void Watch(UndoHistory? history)
	{
		UndoHistory? previous;

		lock (_syncRoot)
		{
			previous = _watched;
			_watched = history;
		}

		if (previous is not null)
			previous.Changed -= HandleHistoryChanged;

		if (history is not null)
			history.Changed += HandleHistoryChanged;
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

		runner?.RaiseCommandStateChanged(UndoId);
		runner?.RaiseCommandStateChanged(RedoId);
	}
}
