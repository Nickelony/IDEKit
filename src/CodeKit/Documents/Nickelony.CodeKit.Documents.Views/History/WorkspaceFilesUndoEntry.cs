using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>
/// The entry of the changes that a workspace edit made to files that no recording view carries: text,
/// created files and renamed or deleted ones.
/// </summary>
/// <remarks>
/// <para>
/// The check of a step runs before any entry does, so each change is checked against a <see cref="FileForecast"/> of what the
/// entries and the changes before it leave. An undo answers
/// blocked when a file is not as the edit left it, and it runs the changes newest first. A redo checks that the files
/// are as they were before the edit and runs the changes in the order they were made. Either is also blocked by a file
/// that another program holds, and by a file or a folder that this process may not change.
/// </para>
/// <para>
/// The text of a document that was renamed or saved as another file after the edit changes under its new name,
/// and the file that has the old name then is never touched. An undo or a redo that would create, rename or delete such
/// a document answers blocked until the document has its name back.
/// </para>
/// <para>
/// A folder that the edit made for a file goes with the undo when nothing is left in it. What somebody else brought there
/// keeps the folder and blocks no step, and so does a folder that somebody else made again after an undo.
/// </para>
/// <para>
/// The entry reads and changes files through the store, and it closes the documents its run opened when it left
/// them clean and shown by no view, so no result carries a list of opened documents. A run takes back what it did when
/// one of its changes fails, so the step stays. When that fails too, the files are in no state that an entry describes, and
/// the failure sets a barrier. A cancellation counts only before the first change.
/// </para>
/// <para>
/// The undo of an edit runs this entry before those of the documents that the edit changed in a view. A change of such a
/// document in the meantime stops their undo, so this entry looks at them before its first change and after its last
/// one, and it takes back what it did when one has another text. A document that the check found with another text is not
/// part of the undo any more.
/// </para>
/// </remarks>
internal sealed class WorkspaceFilesUndoEntry : IUndoEntry, IForeseeableFileChange
{
	private readonly IDocumentViewCoordinator _coordinator;

	private readonly DocumentOpenOptions _existingOnly;
	private readonly DocumentOpenOptions _creating;

	private readonly LocalPathComparisonPolicy _pathComparison;
	private readonly IReadOnlyList<WorkspaceEditAction> _actions;
	private readonly WorkspaceEditFileTracker _files;
	private readonly DocumentHistoryTracker _histories;

	// What the edit left in the documents whose text the views record, and those of them that the running undo changes after this entry.
	private readonly IReadOnlyDictionary<UndoHistory, string> _recordedTexts;
	private IReadOnlyList<UndoHistory> _awaited = [];

	// The actions whose folder an undo deleted, so one that is there again before the redo is not the folder of the edit.
	private readonly HashSet<int> _deletedFolders = [];

	internal WorkspaceFilesUndoEntry(
		IDocumentViewCoordinator coordinator,
		DocumentHistoryTracker histories,
		DocumentOpenOptions? openOptions,
		string description,
		IReadOnlyList<WorkspaceEditAction> actions,
		IReadOnlyDictionary<UndoHistory, string>? recordedTexts = null
	)
	{
		DocumentOpenOptions options = openOptions ?? DocumentOpenOptions.Default;

		_coordinator = coordinator;
		_existingOnly = options with { CreateIfMissing = false };
		_creating = options with { CreateIfMissing = true };
		_pathComparison = coordinator.Documents.Options.IdentityPolicy.DefaultPathComparison;
		_actions = actions;
		_files = new WorkspaceEditFileTracker(histories, _pathComparison, actions);
		_histories = histories;
		_recordedTexts = recordedTexts ?? new Dictionary<UndoHistory, string>();

		Description = description;
	}

	/// <inheritdoc/>
	public string Description { get; }

	/// <inheritdoc/>
	public bool ChecksContent => true;

	/// <summary>The histories of the files that the entry changes, which the entry spans.</summary>
	internal IReadOnlyList<UndoHistory> Histories => _files.Histories;

	/// <inheritdoc/>
	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => CheckAsync(redo: false, cancellationToken);

	/// <inheritdoc/>
	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => CheckAsync(redo: true, cancellationToken);

	/// <inheritdoc/>
	public ValueTask UndoAsync(CancellationToken cancellationToken) => RunAsync(redo: false, cancellationToken);

	/// <inheritdoc/>
	public ValueTask RedoAsync(CancellationToken cancellationToken) => RunAsync(redo: true, cancellationToken);

	/// <inheritdoc/>
	public FileForecast Foresee(FileForecast files, bool isRedo) =>
		ListActions(isRedo, files).Aggregate(files, (left, located) => Foresee(left, located.Action, documents: null));

	private async ValueTask<UndoReadiness> CheckAsync(bool redo, CancellationToken cancellationToken)
	{
		OpenedDocumentTracker documents = new(_coordinator);

		try
		{
			if (await FindRefusalAsync(redo, documents, cancellationToken).ConfigureAwait(false) is { } reason)
				return UndoReadiness.Blocked(reason);

			_awaited = redo ? [] : await FindAwaitedAsync(cancellationToken).ConfigureAwait(false);
			return UndoReadiness.Ready;
		}
		finally
		{
			await documents.CloseAsync().ConfigureAwait(false);
		}
	}

	private async ValueTask RunAsync(bool redo, CancellationToken cancellationToken)
	{
		// The token ends the run before the first change only, because files that a canceled run left half changed match no step.
		cancellationToken.ThrowIfCancellationRequested();

		if (await FindLaterChangeAsync().ConfigureAwait(false) is { } early)
			throw new UndoRefusedException(UndoReadiness.Blocked(early.Message));

		RunState run = new(new OpenedDocumentTracker(_coordinator));

		try
		{
			// The entries before this one ran by now, so nothing is ahead.
			List<LocatedAction> done = [];

			foreach (LocatedAction located in ListActions(redo, new FileForecast(_pathComparison)))
			{
				DocumentOperationFailure? failure = await ChangeAsync(located, run).ConfigureAwait(false);

				if (failure is null)
				{
					if (run.HasChanged)
						done.Add(located);

					continue;
				}

				throw await RefuseAsync(failure, done, run).ConfigureAwait(false);
			}

			run.HasChanged = false;

			if (await FindLaterChangeAsync().ConfigureAwait(false) is { } late)
				throw await RefuseAsync(late, done, run).ConfigureAwait(false);
		}
		finally
		{
			await run.Documents.CloseAsync().ConfigureAwait(false);
		}
	}

	// The step stays while the files are as the check found them.
	private async Task<Exception> RefuseAsync(DocumentOperationFailure failure, IReadOnlyList<LocatedAction> done, RunState run) =>
		!run.HasChanged && await TryTakeBackAsync(done, run).ConfigureAwait(false)
			? new UndoRefusedException(UndoReadiness.Blocked(failure.Message))
			: new IOException(failure.Message);

	// Finds the documents whose text the step changes back after this entry. One that has another text already was undone on its own.
	private async Task<IReadOnlyList<UndoHistory>> FindAwaitedAsync(CancellationToken cancellationToken)
	{
		FileForecast files = _histories.ForeseeFiles(isRedo: false);
		List<UndoHistory> awaited = [];

		foreach ((UndoHistory history, string text) in _recordedTexts)
		{
			if (_histories.Follow(files, history) is not { } document)
				continue;

			if ((document.Text ?? await ReadTextAsync(history, cancellationToken).ConfigureAwait(false)) == text)
				awaited.Add(history);
		}

		return awaited;
	}

	private async Task<DocumentOperationFailure?> FindLaterChangeAsync()
	{
		foreach (UndoHistory history in _awaited)
		{
			DocumentUri documentUri = _histories.LocateDocument(history);

			// A document that was closed or deleted since the check has its text in its file or nowhere.
			if (
				_histories.IsTracked(documentUri)
				&& await ReadTextAsync(history, CancellationToken.None).ConfigureAwait(false) != _recordedTexts[history]
			)
			{
				return Failure($"'{DocumentHistoryTracker.NameOf(documentUri)}' changed in the meantime.");
			}
		}

		return null;
	}

	private ValueTask<string?> ReadTextAsync(UndoHistory history, CancellationToken cancellationToken) =>
		_histories.PublishAndReadTextAsync(_histories.LocateDocument(history), cancellationToken);

	private async Task<DocumentOperationFailure?> ChangeAsync(LocatedAction change, RunState run)
	{
		run.HasChanged = false;

		return await (
			change.Action switch
			{
				TextChangeAction text => WriteTextAsync(text, run),
				FileCreationAction created => CreateFileAsync(created, run),
				FileRenameAction renamed => RenameAsync(renamed, run),
				FileDeletionAction deleted => DeleteFileAsync(deleted, run),
				FolderCreationAction or FolderDeletionAction => Task.FromResult(ChangeFolder(change, run)),
				_ => throw new InvalidOperationException("The action is of no known kind."),
			}
		).ConfigureAwait(false);
	}

	// Each change expects the file as the run left it, so a text that another program wrote since then stops the way back.
	private async Task<bool> TryTakeBackAsync(IReadOnlyList<LocatedAction> done, RunState run)
	{
		// The change that failed can have left a document open at a place that the way back needs.
		await run.Documents.CloseAsync().ConfigureAwait(false);

		foreach (LocatedAction change in done.Reverse())
		{
			if (await ChangeAsync(change with { Action = change.Action.Invert() }, run).ConfigureAwait(false) is not null)
				return false;
		}

		return true;
	}

	// The changes in the order in which a run makes them. A text goes to its document, which can have moved to another name after the edit, and a
	// folder that is not the one of the edit stays.
	private List<LocatedAction> ListActions(bool redo, FileForecast files)
	{
		List<LocatedAction> actions = [];

		for (int step = 0; step < _actions.Count; step++)
		{
			int index = redo ? step : _actions.Count - 1 - step;
			string? laterPath = _files.FindLaterPath(index, files);
			WorkspaceEditAction action = redo ? _actions[index] : _actions[index].Invert();

			if (action is FolderDeletionAction && (laterPath is not null || _deletedFolders.Contains(index)))
				continue;

			actions.Add(new LocatedAction(action is TextChangeAction text && laterPath is not null ? text with { FilePath = laterPath } : action, index, laterPath));
		}

		return actions;
	}

	private FileForecast Foresee(FileForecast files, WorkspaceEditAction action, OpenedDocumentTracker? documents)
	{
		return action switch
		{
			TextChangeAction text => files.AfterWrite(
				text.FilePath,
				text.AfterContent,
				isSaved: SavesText(text, files.Find(text.FilePath)?.DiskPath ?? text.FilePath, documents)
			),

			FileCreationAction created => files.AfterCreate(created.FilePath, created.Content),
			FileRenameAction renamed => files.AfterMove(renamed.OldPath, renamed.NewPath),
			FileDeletionAction deleted => files.AfterDelete(deleted.FilePath),
			FolderCreationAction made when !WillBeFolder(files, made.FolderPath) => files.AfterCreate(made.FolderPath, text: null),
			FolderDeletionAction left when WillBeEmptyFolder(files, left.FolderPath) => files.AfterDelete(left.FolderPath),
			_ => files,
		};
	}

	// Returns why the changes cannot run now, or null when each one will find its file as it was made for. Nothing changes.
	private async Task<string?> FindRefusalAsync(bool redo, OpenedDocumentTracker documents, CancellationToken cancellationToken)
	{
		FileForecast files = _histories.ForeseeFiles(redo);
		string since = redo ? "since the undo" : "after the edit";

		foreach ((WorkspaceEditAction action, int index, string? laterPath) in ListActions(redo, files))
		{
			cancellationToken.ThrowIfCancellationRequested();

			// A text follows its document to any name and a folder is made where there is none, but a file that the edit created, renamed or deleted has
			// to be where the edit or its undo left it.
			if (laterPath is not null && action is not FolderCreationAction && (action is not TextChangeAction || _files.IsRenamedByTheEdit(index)))
				return $"A file of the edit was renamed or saved as '{Path.GetFileName(laterPath)}' later.";

			string? refusal = action switch
			{
				TextChangeAction text => await FindTextRefusalAsync(text.FilePath, text.BeforeContent, index).ConfigureAwait(false)
					?? (
						SavesText(text, text.FilePath, documents)
							? await FindHeldRefusalAsync(text.FilePath, isRewritten: true).ConfigureAwait(false)
							: null
					),

				FileCreationAction created => await FindPlaceRefusalAsync(created.FilePath).ConfigureAwait(false),

				FolderCreationAction made when !WillBeFolder(files, made.FolderPath) => await FindPlaceRefusalAsync(made.FolderPath)
					.ConfigureAwait(false),

				FileRenameAction renamed => await FindRenameRefusalAsync(renamed, index).ConfigureAwait(false),

				FileDeletionAction deleted => await FindTextRefusalAsync(deleted.FilePath, deleted.Content, index).ConfigureAwait(false)
					?? await FindHeldRefusalAsync(deleted.FilePath, isRewritten: true).ConfigureAwait(false),

				_ => null,
			};

			if (refusal is not null)
				return refusal;

			files = Foresee(files, action, documents);
		}

		return null;

		// A file that another document brought to the path is not the one of the change, however alike they are.
		ForeseenItem? FindFile(string path, int index) =>
			files.WillExist(path, Exists) != false && files.Find(path) is { } file && !(file.DiskPath is { } diskPath && _files.IsTaken(index, diskPath))
				? file
				: null;

		string Gone(string path) => $"'{Path.GetFileName(path)}' was renamed or deleted {since}.";

		async Task<string?> FindPlaceRefusalAsync(string path)
		{
			if (files.WillExist(path, Exists) == true)
				return $"'{Path.GetFileName(path)}' exists {since}.";

			if (Path.GetDirectoryName(path) is not { Length: > 0 } folder)
				return null;

			if (files.WillExist(folder, Exists) == false)
				return Gone(folder);

			return files.Find(folder)?.DiskPath is { } diskFolder
				&& await FindHeldAsync(Path.Join(diskFolder, Path.GetFileName(path))).ConfigureAwait(false) is { } held
				? Held(held)
				: null;
		}

		async Task<string?> FindRenameRefusalAsync(FileRenameAction rename, int index)
		{
			if (FindFile(rename.OldPath, index) is null)
				return Gone(rename.OldPath);

			// A rename that only changes the case finds the file itself at its new name.
			return await FindHeldRefusalAsync(rename.OldPath, isRewritten: false).ConfigureAwait(false)
				?? (
					_pathComparison.Comparer.Equals(rename.OldPath, rename.NewPath)
						? null
						: await FindPlaceRefusalAsync(rename.NewPath).ConfigureAwait(false)
				);
		}

		// The changes before a refused one are made by then, and so are the entries of the step that ran before this one, so the check asks first.
		async Task<string?> FindHeldRefusalAsync(string path, bool isRewritten)
		{
			if (files.Find(path)?.DiskPath is not { } diskPath)
				return null;

			return await FindHeldAsync(diskPath).ConfigureAwait(false) is { } held ? Held(held)
				: isRewritten && IsWriteProtected(diskPath) ? $"'{Path.GetFileName(diskPath)}' is read-only."
				: null;
		}

		Task<string?> FindHeldAsync(string diskPath) => Task.Run(() => HeldItemProbe.FindHeldItem(diskPath), cancellationToken);

		string Held(string path) => $"'{Path.GetFileName(path)}' is in use by another program, or this program may not change it.";

		async Task<string?> FindTextRefusalAsync(string path, string expected, int index)
		{
			if (FindFile(path, index) is not { } file)
				return Gone(path);

			string? text = file.Text;

			if (text is null)
			{
				// Nobody knows the text of a file before the change that brings it ran, so the run compares it.
				if (file.DiskPath is not { } diskPath)
					return null;

				text = (await ReadCurrentAsync(diskPath, documents, cancellationToken).ConfigureAwait(false))?.Content;
			}

			return text is null ? Gone(path)
				: text != expected ? Changed(path, since)
				: null;
		}
	}

	private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

	private static bool WillBeFolder(FileForecast files, string path) =>
		files.Find(path) is { Text: null } item && (item.DiskPath is not { } diskPath || Directory.Exists(diskPath));

	private static bool WillBeEmptyFolder(FileForecast files, string path)
	{
		try
		{
			return WillBeFolder(files, path)
				&& files.Find(path) is { IsUnknown: false } folder
				&& files.ListEntries(path, Directory.GetFileSystemEntries).Count == 0
				&& (folder.DiskPath is not { } diskPath || HeldItemProbe.FindHeldItem(diskPath) is null);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	// A Unix-like system asks for the right to change the folder only, which the probe looked at.
	private static bool IsWriteProtected(string path) =>
		OperatingSystem.IsWindows() && File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0;

	// The user saves a text that a view shows, and the host one that the edit left unsaved in a document that is still open. Nobody else would save
	// a document that only this entry opens.
	private bool SavesText(TextChangeAction change, string path, OpenedDocumentTracker? documents)
	{
		var documentUri = DocumentUri.FromLocalPath(path);

		if (_coordinator.GetAttachedViews(documentUri).Count > 0)
			return false;

		return change.WasSaved
			|| !_coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? open)
			|| documents?.HasOpened(open.DocumentKey) == true;
	}

	private static string Changed(string path, string since) => $"'{Path.GetFileName(path)}' changed {since}.";

	// The changes before this one can have waited for a reload, so each change looks again whether its file is still what it was made for.
	private async Task<(DocumentSnapshot? Current, DocumentOperationFailure? Failure)> ReadExpectedAsync(string path, string expected, RunState run)
	{
		DocumentSnapshot? current = await ReadCurrentAsync(path, run.Documents, CancellationToken.None).ConfigureAwait(false);

		return current is null ? (null, Failure($"'{Path.GetFileName(path)}' could not be opened."))
			: current.Content != expected ? (null, Failure(Changed(path, "in the meantime")))
			: (current, null);
	}

	private async Task<DocumentOperationFailure?> WriteTextAsync(TextChangeAction change, RunState run)
	{
		(DocumentSnapshot? current, DocumentOperationFailure? refused) = await ReadExpectedAsync(change.FilePath, change.BeforeContent, run)
			.ConfigureAwait(false);

		if (current is null)
			return refused;

		bool isSaved = SavesText(change, change.FilePath, run.Documents);
		return await WriteAsync(current, change.AfterContent, change.AfterFormat, isSaved, run).ConfigureAwait(false);
	}

	private async Task<DocumentOperationFailure?> WriteAsync(DocumentSnapshot current, string content, TextFileFormat? format, bool isSaved, RunState run)
	{
		using DocumentTextChange change = _histories.BeginTextChange(current.DocumentUri, content);
		TextFileFormat written = format ?? current.FileFormat.WithStyleOf(content);

		DocumentWriteResult write = isSaved
			? await _coordinator.WriteWhenFreeAsync(current, content, written, CancellationToken.None).ConfigureAwait(false)
			: await ReplaceAsync(current, content, written).ConfigureAwait(false);

		run.HasChanged |= write.HasChanged;

		if (write.Written is not null)
			change.Complete();

		return write.Failure;
	}

	private async Task<DocumentWriteResult> ReplaceAsync(DocumentSnapshot current, string content, TextFileFormat format)
	{
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await _coordinator
			.ReplaceWhenFreeAsync(new DocumentReplaceRequest(current.Identity, content, format), CancellationToken.None)
			.ConfigureAwait(false);

		return replaced.StoreResult is { Applied: true, Snapshot: { } changed }
			? new DocumentWriteResult(changed, Failure: null, HasChanged: true)
			: new DocumentWriteResult(Written: null, Failure($"'{NameOf(current)}' could not change its text."), HasChanged: false);
	}

	private async Task<DocumentOperationFailure?> CreateFileAsync(FileCreationAction creation, RunState run)
	{
		string path = creation.FilePath;
		DocumentViewCoordinatorOpenResult created = await run.Documents.OpenAsync(path, _creating, CancellationToken.None).ConfigureAwait(false);

		if (created.Snapshot is not { } snapshot)
			return Failure($"'{Path.GetFileName(path)}' could not be created.");

		if (snapshot is { ExistsOnDisk: true } or { IsDirty: true })
			return Failure($"'{NameOf(snapshot)}' exists in the meantime.");

		return await WriteAsync(snapshot, creation.Content, creation.Format, isSaved: true, run).ConfigureAwait(false);
	}

	private async Task<DocumentOperationFailure?> DeleteFileAsync(FileDeletionAction deletion, RunState run)
	{
		(DocumentSnapshot? current, DocumentOperationFailure? refused) = await ReadExpectedAsync(deletion.FilePath, deletion.Content, run)
			.ConfigureAwait(false);

		if (current is null)
			return refused;

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await _coordinator
			.DeleteWhenFreeAsync(new DocumentDeleteRequest(current.Identity, current.OnDiskStamp), CancellationToken.None)
			.ConfigureAwait(false);

		if (deleted.StoreResult is not { Outcome: DocumentDeleteOutcome.Deleted })
			return deleted.StoreResult?.Failure ?? NotDone(current, "deleted", deleted.StoreResult is { Outcome: DocumentDeleteOutcome.ExternalFileConflict });

		run.HasChanged = true;
		return null;
	}

	private async Task<DocumentOperationFailure?> RenameAsync(FileRenameAction rename, RunState run)
	{
		(string from, string to, bool isFolder) = rename;

		if (isFolder)
		{
			DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult> movedFolder = await _coordinator
				.RenameFolderWhenFreeAsync(new DocumentFolderRenameRequest(from, to), CancellationToken.None)
				.ConfigureAwait(false);

			run.HasChanged |= movedFolder.StoreResult is { Outcome: DocumentFolderRenameOutcome.Renamed or DocumentFolderRenameOutcome.MoveStateUnknown };

			return movedFolder.StoreResult is { Outcome: DocumentFolderRenameOutcome.Renamed or DocumentFolderRenameOutcome.Unchanged }
				? null
				: movedFolder.StoreResult?.Failure ?? Failure($"The folder '{Path.GetFileName(from)}' could not be moved.");
		}

		DocumentSnapshot? current = await ReadCurrentAsync(from, run.Documents, CancellationToken.None).ConfigureAwait(false);

		if (current is null)
			return Failure($"'{Path.GetFileName(from)}' could not be opened.");

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> moved = await _coordinator
			.RenameWhenFreeAsync(new DocumentRenameRequest(current.Identity, current.OnDiskStamp, to), CancellationToken.None)
			.ConfigureAwait(false);

		run.HasChanged |= moved.StoreResult.Outcome is DocumentRenameOutcome.Renamed or DocumentRenameOutcome.MoveStateUnknown;

		return moved.StoreResult.Outcome is DocumentRenameOutcome.Renamed or DocumentRenameOutcome.Unchanged
			? null
			: moved.StoreResult.Failure ?? NotDone(current, "moved", moved.StoreResult.Outcome == DocumentRenameOutcome.ExternalFileConflict);
	}

	private DocumentOperationFailure? ChangeFolder(LocatedAction change, RunState run)
	{
		if (change.Action is FolderDeletionAction { FolderPath: var left })
		{
			if (LocalFolder.DeleteIfEmpty(left))
			{
				_ = _deletedFolders.Add(change.Index);
				run.HasChanged = true;
			}

			return null;
		}

		if (change.Action is not FolderCreationAction { FolderPath: var made } || Directory.Exists(made))
			return null;

		if (LocalFolder.Create(made) is { } failure)
			return failure;

		_ = _deletedFolders.Remove(change.Index);
		run.HasChanged = true;

		return null;
	}

	// The snapshot of a file as it is now: the tracked document after its views published, or the file opened from disk. A file that is gone gives null.
	private async Task<DocumentSnapshot?> ReadCurrentAsync(string path, OpenedDocumentTracker documents, CancellationToken cancellationToken)
	{
		var documentUri = DocumentUri.FromLocalPath(path);

		if (!_coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? tracked))
		{
			DocumentViewCoordinatorOpenResult result = await documents.OpenAsync(path, _existingOnly, cancellationToken).ConfigureAwait(false);

			if (result.Snapshot is not { } snapshot)
				return null;

			tracked = snapshot;
		}

		DocumentViewCoordinatorPublicationResult published = await _coordinator
			.PublishPendingEditsAsync(documentUri, cancellationToken)
			.ConfigureAwait(false);

		return published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Synchronized ? published.Snapshot ?? tracked : null;
	}

	private static string NameOf(DocumentSnapshot document) => DocumentHistoryTracker.NameOf(document.DocumentUri);

	private static DocumentOperationFailure NotDone(DocumentSnapshot document, string change, bool isConflict) =>
		Failure($"'{NameOf(document)}' could not be {change}{(isConflict ? ", because another program changed the file" : string.Empty)}.");

	private static DocumentOperationFailure Failure(string message) => new(DocumentViewOperationFailureCodes.UndoFailed, message);

	/// <summary>One change of a run.</summary>
	/// <param name="Action">The change, with a text at the path that its document has before the run.</param>
	/// <param name="Index">The index of the change of the edit that it repeats or takes back.</param>
	/// <param name="LaterPath">The path that the document got after the edit, or <see langword="null"/> when it is where the edit left it.</param>
	private sealed record LocatedAction(WorkspaceEditAction Action, int Index, string? LaterPath);

	/// <summary>What the changes of a run share.</summary>
	private sealed class RunState(OpenedDocumentTracker documents)
	{
		/// <summary>The documents that the run opened, which it closes at its end.</summary>
		internal OpenedDocumentTracker Documents { get; } = documents;

		/// <summary>Whether a file, a folder or a document can be another one than before the last change.</summary>
		internal bool HasChanged { get; set; }
	}
}
