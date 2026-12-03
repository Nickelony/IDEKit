using System.Text;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Editing;

/// <summary>
/// Turns the steps of one apply into the entries of its undo group: the text that no recorder carries,
/// created and renamed files, and barriers.
/// </summary>
/// <remarks>
/// <para>
/// A document that a recording view shows is recorded by the recorder of that view
/// as the replacement refreshes the view, so only the text of the other documents is kept here. The kept changes
/// form one entry that checks and runs them together. The entry spans the histories of the files that it changes,
/// so typing in any of those files blocks the undo of the edit, and the step of those files cannot be cut apart.
/// </para>
/// <para>
/// A change that cannot be taken back, such as a deleted folder or a file that a rename replaced, records a barrier
/// in the histories of the files it deleted or overwrote. The text of a deleted file is kept up to the limit
/// of the options, and a larger file is a barrier too.
/// </para>
/// </remarks>
internal sealed class WorkspaceEditRecorder(
	DocumentHistoryTracker histories,
	IDocumentViewCoordinator coordinator,
	WorkspaceEditApplierOptions options
) : IWorkspaceEditObserver
{
	private readonly List<WorkspaceEditAction> _actions = [];
	private readonly List<DocumentUri> _touched = [];
	private readonly DocumentUriComparer _comparer = coordinator.Documents.Options.IdentityPolicy.Comparer;

	/// <inheritdoc/>
	public void TextEditsApplied(WorkspaceEditApplyResult result)
	{
		if (result.Replacement is not { } replacement)
			return;

		HashSet<DocumentUri> committed = new(result.SavedDocuments.Select(static snapshot => snapshot.DocumentUri), _comparer);

		foreach (DocumentReplacementChange change in replacement.Changes.DocumentChanges)
		{
			if (histories.IsRecorded(histories.GetOrCreateHistory(change.DocumentUri)))
				continue;

			if (change.DocumentUri.LocalPath is not { } filePath)
			{
				histories.GetOrCreateHistory(change.DocumentUri).RecordBarrier("a change of a document that is no file");
				continue;
			}

			Keep(
				change.DocumentUri,

				new TextChangeAction(
					filePath,
					BeforeContent: change.BeforeContent,
					AfterContent: change.AfterContent,
					BeforeFormat: change.BeforeFileFormat,
					WasSaved: committed.Contains(change.DocumentUri)
				)
			);
		}
	}

	/// <inheritdoc/>
	public void ResourceOperationRan(ResourceOperationResult result)
	{
		if (result.Outcome != ResourceOperationOutcome.Applied)
			return;

		switch (result.Operation)
		{
			case CreateFile { Overwrite: true, DocumentUri: { LocalPath: { } emptiedPath } emptiedUri } when result.Previous is { } previous:
				if (!histories.IsRecorded(histories.GetOrCreateHistory(emptiedUri)))
				{
					Keep(
						emptiedUri,

						new TextChangeAction(
							FilePath: emptiedPath,
							BeforeContent: previous.Content,
							AfterContent: string.Empty,
							BeforeFormat: previous.FileFormat,
							WasSaved: true
						)
					);
				}

				break;

			case CreateFile { Overwrite: true, DocumentUri: var overwritten }:
				histories.GetOrCreateHistory(overwritten).RecordBarrier("a file that the edit overwrote");
				break;

			case CreateFile { DocumentUri: { LocalPath: { } createdPath } createdUri }:
				Keep(createdUri, new FileCreationAction(createdPath));
				break;

			case RenameFile { Overwrite: true, NewDocumentUri: var replaced }:
				histories.GetOrCreateHistory(replaced).RecordBarrier("a file that a rename of the edit replaced");
				break;

			case RenameFile { OldDocumentUri.LocalPath: { } oldPath, NewDocumentUri: { LocalPath: { } newPath } newUri }:
				Keep(newUri, new FileRenameAction(oldPath, newPath, IsFolder: Directory.Exists(newPath)));
				break;

			case DeleteFile { DocumentUri: { LocalPath: { } deletedPath } deletedUri }
				when result.Previous is { } kept && Encoding.UTF8.GetByteCount(kept.Content) <= options.MaxKeptContentBytes:
				Keep(deletedUri, new FileDeletionAction(deletedPath, kept.Content, kept.FileFormat));
				break;

			case DeleteFile { DocumentUri: { LocalPath: { } deletedFolder } deleted } when result.Previous is null && !File.Exists(deletedFolder):
				RecordFolderBarrier(deletedFolder, "a folder that the edit deleted");
				histories.GetOrCreateHistory(deleted).RecordBarrier("a file that the edit deleted");

				break;

			case DeleteFile { DocumentUri: var deletedLarge }:
				histories.GetOrCreateHistory(deletedLarge).RecordBarrier("a file that the edit deleted");
				break;
		}
	}

	/// <summary>
	/// Records the kept changes as one entry of the group that spans the histories of the files they touch.
	/// </summary>
	internal void Complete()
	{
		if (_actions.Count == 0)
			return;

		var entry = new WorkspaceFilesUndoEntry(
			coordinator,
			openOptions: options.OpenOptions,
			description: options.UndoDescription,
			actions: [.. _actions],
			textWritten: histories.NoteText
		);

		histories.UndoTracker.RecordSpanning(entry, [.. _touched.Distinct(_comparer).Select(histories.GetOrCreateHistory)]);
	}

	private void Keep(DocumentUri documentUri, WorkspaceEditAction action)
	{
		_actions.Add(action);
		_touched.Add(documentUri);
	}

	private void RecordFolderBarrier(string folderPath, string description)
	{
		foreach (UndoHistory history in histories.GetHistoriesUnder(folderPath))
			history.RecordBarrier(description);
	}
}
