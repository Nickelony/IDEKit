using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// The host-facing facade of the file operations: it plans an operation, asks the user about conflicts, runs the steps
/// through the participants, records the undo entry, and reports the changed folders.
/// </summary>
/// <remarks>
/// <para>
/// A method plans on the calling thread and runs on a pool thread. The folder listings of the plan and of the conflict
/// check run on the calling thread before the first await, so a slow or remote
/// <see cref="IWritableFileTreeFileSystem"/> blocks the caller there. The conflict resolver runs on the calling thread
/// too, so it may show a dialog, and a transfer that asked it plans again after its answer, on the thread that resumed.
/// The steps, the participants and the trash run on a pool thread, and the service may raise
/// <see cref="FoldersChanged"/> on one, so a host that updates a window from the event marshals to its UI thread.
/// </para>
/// <para>
/// A service runs one operation at a time, and the undo and the redo of its entries wait their turn too,
/// so a participant sees one operation at a time and the history records the entries in the order the operations ran.
/// An operation that waits ends as <see cref="FileOperationOutcome.Canceled"/> when its token is canceled.
/// </para>
/// <para>
/// A method plans at the call, before it waits for its turn, so an operation that waited runs the plan it made then:
/// a step that an earlier operation made impossible fails, and a delete takes what the folder holds when it runs.
/// An undo is the exception, because the history checks it before it waits for its turn: it checks again once the run
/// is held, and it refuses, with its entry kept, when the run in front of it changed what the entry needs.
/// </para>
/// <para>
/// A participant runs inside the run, and so does a handler of <see cref="UndoHistory.Changed"/> that the record
/// of the entry raises, because the entry is recorded while the run is held; the undo and the redo of an entry call the
/// participants too. A call of this service from there cannot wait for the run it is in. An operation is refused at the
/// call, awaited or not: the returned task faults with <see cref="InvalidOperationException"/> before anything runs. An
/// undo or a redo ends as <see cref="UndoOutcome.Refused"/> with its entry kept when the caller awaits it, and also when
/// it does not and the caller is inside an undo or a redo of the service. One that a caller inside an operation starts
/// and does not await is checked only when its entry runs, so it is refused while the run lasts and runs after the run
/// ends. A host that wants an operation to follow the current one without waiting for it starts it where the execution
/// context does not flow, such as in <c>Task.Run</c> under <c>ExecutionContext.SuppressFlow</c>.
/// </para>
/// <para>
/// An entry names the paths of its operation as its <see cref="IUndoEntry.Places"/>, where a folder covers what it
/// holds, so the author that the call named can undo an operation while a later one of another author touched other
/// paths. An operation that cannot be undone, such as a permanent delete or a move that replaces an item, records a
/// barrier for its paths, because an undo of an older entry there would act on a state that is gone. A service with a
/// <see cref="IFileTrash"/> deletes into the trash instead, and that delete undoes. The entry of an operation joins the
/// group that is open in the calling flow, so an operation that a command runs is part of the step of that command and
/// belongs to the author of the group.
/// </para>
/// </remarks>
public sealed class FileOperationService
{
	private readonly IWritableFileTreeFileSystem _fileSystem;
	private readonly FileOperationRunner _runner;
	private readonly IFileConflictResolver? _conflictResolver;
	private readonly IFileTrash? _trash;
	private readonly FileOperationEntryTracker _entries;
	private readonly Action<Exception> _reportFault;

	/// <summary>Creates a service.</summary>
	/// <param name="fileSystem">The file system to change.</param>
	/// <param name="namePolicy">
	/// The naming rules, or <see langword="null"/> for the rules of the current platform.
	/// </param>
	/// <param name="participants">The participants that follow each step, or <see langword="null"/> for none.</param>
	/// <param name="conflictResolver">
	/// Settles the conflicts of a move or a copy, or <see langword="null"/> to keep both items.
	/// </param>
	/// <param name="history">
	/// The undo history to record in, or <see langword="null"/> for the history of a tracker that the service creates.
	/// </param>
	/// <param name="trash">
	/// Receives the items that <see cref="DeleteAsync"/> removes, so the delete can be undone,
	/// or <see langword="null"/> to delete for good.
	/// </param>
	/// <param name="nesting">
	/// The rules whose nested files follow the rename of their parent, or <see langword="null"/> for a rename
	/// of one item.
	/// </param>
	/// <param name="messages">
	/// The texts of the issues, the results and the labels of the operations, which are the titles of the undo history,
	/// or <see langword="null"/> for <see cref="FileOperationMessages.Default"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives what host code threw where it changes no outcome, or <see langword="null"/> to drop it: a handler of
	/// <see cref="FoldersChanged"/>, the rollback of a participant, and a file system or a trash that failed with another
	/// exception than <see cref="IWritableFileTreeFileSystem"/> names. It is called on any thread, and what it throws
	/// itself is dropped.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="fileSystem"/> is <see langword="null"/>.</exception>
	public FileOperationService(
		IWritableFileTreeFileSystem fileSystem,
		FileNamePolicy? namePolicy = null,
		IReadOnlyList<IFileOperationParticipant>? participants = null,
		IFileConflictResolver? conflictResolver = null,
		UndoHistory? history = null,
		IFileTrash? trash = null,
		FileNestingPolicy? nesting = null,
		FileOperationMessages? messages = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);

		Messages = messages ?? FileOperationMessages.Default;

		_fileSystem = fileSystem;
		// The steps that ran still have to reach the history, so what the reporter throws itself ends here.
		_reportFault = fault => _ = CallbackContainment.TryRun(() => reportFault?.Invoke(fault), _ => { });
		_runner = new FileOperationRunner(fileSystem, participants, trash, Messages, _reportFault);
		_conflictResolver = conflictResolver;
		_trash = trash;

		Planner = new FileOperationPlanner(fileSystem, namePolicy, nesting, Messages);
		History = history ?? new UndoTracker().CreateHistory(this);
		_entries = new FileOperationEntryTracker(History);
	}

	/// <summary>Raised after an operation, an undo or a redo changed the content of folders.</summary>
	/// <remarks>
	/// The change is made and recorded by then, so a handler that throws changes no outcome. The exception goes to the
	/// <c>reportFault</c> of the constructor, and the handlers after it still run.
	/// </remarks>
	public event EventHandler<FoldersChangedEventArgs>? FoldersChanged;

	/// <summary>
	/// The planner the service plans with, which a policy also uses to check a name while the user types.
	/// </summary>
	public FileOperationPlanner Planner { get; }

	/// <summary>The operations that can be undone and redone.</summary>
	public UndoHistory History { get; }

	/// <summary>
	/// The texts that the service and the planner use, which a file tree policy over the service reads for its own.
	/// </summary>
	public FileOperationMessages Messages { get; }

	/// <summary>Creates a file or a folder, and the folders above it that do not exist.</summary>
	/// <param name="parentFolderPath">The folder that receives the item.</param>
	/// <param name="rawInput">What the user typed, such as <c>a/b/c.txt</c>.</param>
	/// <param name="isFolder">Whether the last segment is a folder even without a trailing slash.</param>
	/// <param name="author">
	/// Who asks for the operation, as <see cref="IUndoEntry.Author"/> describes, or <see langword="null"/> for the author
	/// that has no name.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="parentFolderPath"/> or <paramref name="rawInput"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="author"/> is empty or whitespace-only.</exception>
	/// <exception cref="InvalidOperationException">The call comes from inside a run of this service.</exception>
	public Task<FileOperationResult> CreateAsync(
		string parentFolderPath,
		string rawInput,
		bool isFolder,
		string? author = null,
		CancellationToken cancellationToken = default
	) => RunAsync(Planner.PlanCreate(parentFolderPath, rawInput, isFolder), author, cancellationToken);

	/// <summary>
	/// Renames a file or a folder, and the files nested under a file when the service has a nesting policy.
	/// </summary>
	/// <param name="path">The item.</param>
	/// <param name="newName">The new name.</param>
	/// <param name="author">
	/// Who asks for the operation, as <see cref="IUndoEntry.Author"/> describes, or <see langword="null"/> for the author
	/// that has no name.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="path"/> or <paramref name="newName"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="author"/> is empty or whitespace-only.</exception>
	/// <exception cref="InvalidOperationException">The call comes from inside a run of this service.</exception>
	public Task<FileOperationResult> RenameAsync(string path, string newName, string? author = null, CancellationToken cancellationToken = default) =>
		RunAsync(Planner.PlanRename(path, newName), author, cancellationToken);

	/// <summary>
	/// Moves or copies items into a folder, asking the resolver what to do with an item that lands on an existing one.
	/// </summary>
	/// <param name="sourcePaths">The items.</param>
	/// <param name="destinationFolderPath">The path of the folder that receives them.</param>
	/// <param name="mode">Whether the items move or are copied.</param>
	/// <param name="author">
	/// Who asks for the operation, as <see cref="IUndoEntry.Author"/> describes, or <see langword="null"/> for the author
	/// that has no name.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="sourcePaths"/> or <paramref name="destinationFolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="author"/> is empty or whitespace-only.</exception>
	/// <exception cref="InvalidOperationException">The call comes from inside a run of this service.</exception>
	public async Task<FileOperationResult> TransferAsync(
		IReadOnlyList<string> sourcePaths,
		string destinationFolderPath,
		FileTransferMode mode,
		string? author = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(sourcePaths);
		ArgumentNullException.ThrowIfNull(destinationFolderPath);

		// The question of the resolver comes after the refusals, so a call that cannot run asks the user nothing.
		ThrowIfBlank(author);
		ThrowIfInsideRun();

		IReadOnlyList<FileConflict> conflicts = Planner.FindTransferConflicts(sourcePaths, destinationFolderPath);
		Dictionary<string, FileConflictPolicy>? resolutions = null;

		if (conflicts.Count > 0 && _conflictResolver is not null)
		{
			IReadOnlyList<FileConflictPolicy> answers;

			try
			{
				answers = await _conflictResolver.ResolveAsync(conflicts, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				return CreateCanceledResult();
			}

			if (answers.Count != conflicts.Count || answers.Contains(FileConflictPolicy.Cancel))
				return CreateCanceledResult();

			resolutions = new Dictionary<string, FileConflictPolicy>(LocalPathComparisonPolicy.ForCurrentPlatform.Comparer);

			for (int index = 0; index < conflicts.Count; index++)
				resolutions[conflicts[index].SourcePath] = answers[index];
		}

		return await RunAsync(Planner.PlanTransfer(sourcePaths, destinationFolderPath, mode, resolutions), author, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deletes items into the trash when the service has one, so the delete undoes; otherwise, deletes them for good.
	/// </summary>
	/// <param name="paths">The items.</param>
	/// <param name="author">
	/// Who asks for the operation, as <see cref="IUndoEntry.Author"/> describes, or <see langword="null"/> for the author
	/// that has no name.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="author"/> is empty or whitespace-only.</exception>
	/// <exception cref="InvalidOperationException">The call comes from inside a run of this service.</exception>
	public Task<FileOperationResult> DeleteAsync(IReadOnlyList<string> paths, string? author = null, CancellationToken cancellationToken = default) =>
		RunAsync(Planner.PlanDelete(paths, toTrash: _trash is not null), author, cancellationToken);

	/// <summary>
	/// Deletes items for good, whether or not the service has a trash, which ends the undo of older operations on them.
	/// </summary>
	/// <param name="paths">The items.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The call comes from inside a run of this service.</exception>
	public Task<FileOperationResult> DeletePermanentlyAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken = default) =>
		RunAsync(Planner.PlanDelete(paths), author: null, cancellationToken);

	// A blank author would be a step of the author that has no name, which the caller did not ask for.
	private static void ThrowIfBlank(string? author)
	{
		if (author is not null)
			ArgumentException.ThrowIfNullOrWhiteSpace(author);
	}

	private void ThrowIfInsideRun()
	{
		if (_runner.IsInsideRun)
			throw new InvalidOperationException(FileOperationRunner.ReentryMessage);
	}

	private FileOperationResult CreateCanceledResult() => new(FileOperationOutcome.Canceled, [], []) { Message = Messages.OperationCanceled };

	private async Task<FileOperationResult> RunAsync(FileOperationPlan plan, string? author, CancellationToken cancellationToken)
	{
		ThrowIfBlank(author);
		ThrowIfInsideRun();

		// The entry is recorded while the run is still held, so the copies it snapshots and the order of the history are not
		// overtaken by the next operation. FoldersChanged is raised after the hold.
		FileOperationResult result = await _runner
			.RunAsync(plan, cancellationToken, whileHeld: ran => RecordHistory(plan, author, ran))
			.ConfigureAwait(false);

		RaiseFoldersChanged(result);

		return result;
	}

	private void RecordHistory(FileOperationPlan plan, string? author, FileOperationResult result)
	{
		if (result.CompletedSteps.Count == 0)
			return;

		LocalPathComparisonPolicy pathComparison = Planner.NamePolicy.PathComparison;
		IReadOnlyList<FileOperationPlan> items = FileOperationPlanner.SplitItems(plan with { Steps = result.CompletedSteps }, Messages);

		FileOperationPlan[] inverses =
		[
			.. items
				.Where(_ => plan.IsReversible)
				.Select(item => FileOperationPlanner.CreateInverse(item.Label, item.Steps, Messages))
				.OfType<FileOperationPlan>(),
		];

		if (inverses.Length < items.Count)
		{
			History.RecordBarrier(plan.Label, FileOperationPlaces.Of(result.CompletedSteps, pathComparison));
			return;
		}

		FileOperationEntryTracker? groupEntries = History.Tracker.CurrentGroup is null ? null : _entries;
		FileStepProbe probe = new(_fileSystem, _trash, pathComparison, Messages);

		// An undo goes on without an entry of a group whose item is gone, so each item has its own.
		using UndoGroup? group = items.Count > 1 && groupEntries is null ? History.Tracker.BeginGroup(plan.Label, author) : null;

		foreach ((FileOperationPlan item, FileOperationPlan inverse) in items.Zip(inverses))
		{
			var entry = new FileOperationUndoEntry(
				forward: item,
				inverse,
				runner: _runner,
				probe,
				tracker: History.Tracker,
				changed: RaiseFoldersChanged,
				groupEntries,
				pathComparison,
				places: FileOperationPlaces.Of(item.Steps, pathComparison),
				Messages
			)
			{
				Author = author,
			};

			History.Record(entry);
		}
	}

	private void RaiseFoldersChanged(FileOperationResult result)
	{
		if (result.CompletedSteps.Count == 0 || FoldersChanged is not { } subscribers)
			return;

		List<string> created = [];
		List<string> deleted = [];

		foreach (FileOperationStep step in result.CompletedSteps)
		{
			switch (step.Kind)
			{
				case FileOperationStepKind.Delete:
					deleted.Add(step.TargetPath);
					break;

				case FileOperationStepKind.Move:
					created.Add(step.TargetPath);

					if (step.SourcePath is not null)
						deleted.Add(step.SourcePath);

					break;

				default:
					// A copy leaves its source in place, so it expects no deletion; a restore brings the item back to its path.
					created.Add(step.TargetPath);
					break;
			}
		}

		var args = new FoldersChangedEventArgs(
			folderPaths: result.ChangedFolderPaths,
			createdPaths: created,
			deletedPaths: deleted,
			steps: result.CompletedSteps
		);

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler<FoldersChangedEventArgs>)subscriber;
			_ = CallbackContainment.TryRun(() => handler(this, args), _reportFault);
		}
	}
}
