using System.Text;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Editing;

/// <summary>
/// Turns the steps of one apply into the entries of its undo group: the text that no recorder carries,
/// created and renamed files, new folders, and barriers.
/// </summary>
/// <remarks>
/// <para>
/// A document that a recording view shows is recorded by the recorder of that view as the replacement refreshes the
/// view. A view can open and close at any moment of the edit, so each change of a text tells whether a recorder took it,
/// and only the text of the other documents is kept here. The kept changes form one entry that checks and runs them
/// together. The entry spans the histories of the files that it changes, so typing in any of those files blocks the undo
/// of the edit, and the step of those files cannot be cut apart.
/// </para>
/// <para>
/// Typing and saves come only to a document that a view shows. So the kept changes are recorded when the edit ends, or at
/// once when one of their documents has a view or a document opens. The changes after that form another entry of the group.
/// </para>
/// <para>
/// The edit holds the histories of its documents from before its first change until it recorded, so an undo and another
/// edit that would change them meanwhile are refused, and an edit that finds one of them held changes nothing.
/// </para>
/// <para>
/// A change that cannot be taken back, such as a deleted folder, records a barrier in the histories of the files it
/// deleted. The text of a deleted or replaced file is kept up to the limit of the options, and a larger file is a
/// barrier too.
/// </para>
/// </remarks>
internal sealed class WorkspaceEditRecorder : IWorkspaceEditObserver, IDisposable
{
	private readonly DocumentHistoryTracker _histories;
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly WorkspaceEditApplierOptions _options;
	private readonly UndoGroup _group;

	private readonly List<(UndoHistory History, UndoGroup Place)> _places = [];

	// A document can open on another thread than the one that the edit runs on.
	private readonly object _syncRoot = new();
	private readonly List<WorkspaceEditAction> _actions = [];
	private readonly Dictionary<UndoHistory, string> _recordedTexts = [];

	// The newest change of each text that the edit keeps, which learns after all of them whether its document was saved.
	private readonly Dictionary<DocumentUri, TextChangeAction> _texts;

	/// <param name="histories">The histories that the edit is recorded in.</param>
	/// <param name="coordinator">The coordinator whose store holds the documents.</param>
	/// <param name="options">The options of the applier.</param>
	/// <param name="group">The group of the edit.</param>
	internal WorkspaceEditRecorder(
		DocumentHistoryTracker histories,
		IDocumentViewCoordinator coordinator,
		WorkspaceEditApplierOptions options,
		UndoGroup group
	)
	{
		_histories = histories;
		_coordinator = coordinator;
		_options = options;
		_group = group;
		_texts = new Dictionary<DocumentUri, TextChangeAction>(coordinator.Documents.Options.IdentityPolicy.Comparer);

		histories.DocumentOpening += HandleDocumentOpening;
	}

	/// <inheritdoc/>
	public IReadOnlyList<WorkspaceEditPlanIssue> TakePlaces(WorkspaceEdit edit)
	{
		List<WorkspaceEditPlanIssue> held = [];

		foreach (UndoHistory history in FindHistories(edit).Distinct())
		{
			if (history.TryBeginGroup(_options.UndoDescription, UndoPlaces.Everything, out UndoGroup? place, out _))
				_places.Add((history, place));
			else
				held.Add(new WorkspaceEditPlanIssue(_histories.LocateDocument(history), WorkspaceEditPlanIssueKind.ChangeInProgress));
		}

		return held;
	}

	/// <inheritdoc/>
	public DocumentTextChange BeginTextChange(DocumentUri documentUri, string text) => _histories.BeginTextChange(documentUri, text);

	/// <inheritdoc/>
	public void TextChanged(DocumentTextChange change, DocumentSnapshot after)
	{
		if (change.Before is { } before)
			AddText(change, before, after.FileFormat, isSaved: false);
	}

	/// <inheritdoc/>
	public void TextEditsApplied(WorkspaceEditApplyResult result)
	{
		foreach (DocumentSnapshot saved in result.SavedDocuments)
		{
			if (_texts.TryGetValue(saved.DocumentUri, out TextChangeAction? action))
				action.WasSaved = true;
		}
	}

	/// <inheritdoc/>
	public void ResourceOperationRan(ResourceOperationResult result, DocumentTextChange? change)
	{
		// A folder and the file at the new name change before the move, so they have changed also when the move then fails.
		foreach (string folder in result.MadeFolders)
			Add(new FolderCreationAction(folder));

		if (result is { Operation: RenameFile { NewDocumentUri: { LocalPath: { } replacedPath } replacedUri }, Previous: { } replaced })
			RecordDeletion(replacedUri, replacedPath, replaced, "a file that a rename of the edit replaced");

		if (result.Outcome != ResourceOperationOutcome.Applied)
			return;

		switch (result.Operation)
		{
			case CreateFile when change is not null && result.Previous is { } previous:
				if (change.IsRecorded || previous.Content.Length > 0)
					AddText(change, previous, previous.FileFormat, isSaved: true);

				break;

			case CreateFile { DocumentUri.LocalPath: { } createdPath }:
				Add(new FileCreationAction(createdPath, Content: string.Empty, Format: null));
				break;

			case RenameFile { OldDocumentUri.LocalPath: { } oldPath, NewDocumentUri.LocalPath: { } newPath }:
				Add(new FileRenameAction(oldPath, newPath, result.IsFolder));
				break;

			case DeleteFile { DocumentUri: { LocalPath: { } deletedPath } deletedUri } when result.Previous is { } kept:
				RecordDeletion(deletedUri, deletedPath, kept, "a file that the edit deleted");
				break;

			case DeleteFile { DocumentUri: { LocalPath: { } deletedFolder } deleted } when result.IsFolder:
				RecordFolderBarrier(deletedFolder, "a folder that the edit deleted");
				_histories.GetOrCreateHistory(deleted).RecordBarrier("a file that the edit deleted");

				break;
		}
	}

	/// <summary>
	/// Records the changes kept so far as one entry of the group that spans the histories of the files they touch.
	/// </summary>
	internal void Complete()
	{
		WorkspaceEditAction[] actions;
		Dictionary<UndoHistory, string> recordedTexts;

		lock (_syncRoot)
		{
			actions = [.. _actions];
			recordedTexts = new Dictionary<UndoHistory, string>(_recordedTexts);
			_actions.Clear();
		}

		if (actions.Length == 0)
			return;

		var entry = new WorkspaceFilesUndoEntry(
			_coordinator,
			_histories,
			openOptions: _options.OpenOptions,
			description: _options.UndoDescription,
			actions,
			recordedTexts
		);

		_histories.UndoTracker.RecordSpanning(entry, entry.Histories, _group);
	}

	/// <summary>Lets go of the documents that <see cref="TakePlaces"/> took.</summary>
	public void Dispose()
	{
		_histories.DocumentOpening -= HandleDocumentOpening;

		foreach ((UndoHistory history, UndoGroup place) in _places)
		{
			place.Dispose();
			_histories.NoteReleased(history);
		}
	}

	private void HandleDocumentOpening(object? sender, EventArgs e) => Complete();

	private void Add(WorkspaceEditAction action)
	{
		lock (_syncRoot)
			_actions.Add(action);
	}

	private void AddText(DocumentTextChange change, DocumentSnapshot before, TextFileFormat format, bool isSaved)
	{
		DocumentUri documentUri = before.DocumentUri;
		UndoHistory history = _histories.GetOrCreateHistory(documentUri);

		if (change.IsRecorded)
		{
			lock (_syncRoot)
				_recordedTexts[history] = change.Text;

			return;
		}

		if (_histories.IsRecordedLater(history, documentUri, change.Text))
			return;

		if (documentUri.LocalPath is not { } filePath)
		{
			history.RecordBarrier("a change of a document that is no file");
			return;
		}

		TextChangeAction action = new(
			filePath,
			BeforeContent: before.Content,
			AfterContent: change.Text,
			BeforeFormat: before.FileFormat,
			AfterFormat: format,
			WasSaved: isSaved
		);

		_texts[documentUri] = action;
		Add(action);

		if (_coordinator.GetAttachedViews(documentUri).Count == 0)
			return;

		// The store told of a save of the document before the history had the change.
		Complete();
		_histories.FollowStore(documentUri);
	}

	// A path that a file operation of the edit names counts with the histories that are there. A new one would be in the way of the history that
	// a rename of the edit brings there, so the text edits after the operation make none either.
	private IEnumerable<UndoHistory> FindHistories(WorkspaceEdit edit)
	{
		LocalPathComparisonPolicy pathComparison = _coordinator.Documents.Options.IdentityPolicy.DefaultPathComparison;
		List<string> operated = [];

		foreach (WorkspaceChange change in edit.Changes)
		{
			if (change is TextDocumentEdit { DocumentUri: { } documentUri })
			{
				string? path = documentUri.LocalPath;

				if (path is null ? _histories.IsTracked(documentUri) : !operated.Exists(folder => LocalPath.IsFolderOrDescendant(path, folder, pathComparison)))
					yield return _histories.GetOrCreateHistory(documentUri);

				continue;
			}

			DocumentUri[] named = change switch
			{
				CreateFile create => [create.DocumentUri],
				RenameFile rename => [rename.OldDocumentUri, rename.NewDocumentUri],
				DeleteFile delete => [delete.DocumentUri],
				_ => [],
			};

			foreach (string path in named.Select(static uri => uri.LocalPath).OfType<string>())
			{
				operated.Add(path);

				foreach (UndoHistory history in _histories.GetHistoriesUnder(path))
					yield return history;
			}
		}
	}

	private void RecordDeletion(DocumentUri documentUri, string path, DocumentSnapshot deleted, string barrier)
	{
		if (Encoding.UTF8.GetByteCount(deleted.Content) <= _options.MaxKeptContentBytes)
			Add(new FileDeletionAction(path, deleted.Content, deleted.FileFormat));
		else
			_histories.GetOrCreateHistory(documentUri).RecordBarrier(barrier);
	}

	private void RecordFolderBarrier(string folderPath, string description)
	{
		foreach (UndoHistory history in _histories.GetHistoriesUnder(folderPath))
			history.RecordBarrier(description);
	}
}
