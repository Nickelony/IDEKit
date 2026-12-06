using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.Views.Drafts;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Keeps the unsaved text of the open documents as drafts in the application data of the user,
/// and offers them back at the next start.
/// </summary>
/// <remarks>
/// The synchronizer runs from the construction on the UI thread. <see cref="RestoreAsync"/> puts each draft
/// back as an unsaved change unless the file changed since, and <see cref="ClearAsync"/> deletes every draft
/// once the user decided what to do with the unsaved text, which a close does.
/// </remarks>
internal sealed class SampleDrafts : IDisposable
{
	private readonly DocumentDraftStore _store;
	private readonly DocumentDraftSynchronizer _synchronizer;
	private readonly DocumentDraftRestorer _restorer;
	private readonly SampleDocuments _documents;
	private readonly SampleTabs _tabs;
	private readonly SampleStatusBar _statusBar;

	/// <param name="draftsFolderPath">The folder that holds the drafts.</param>
	/// <param name="documents">The documents whose unsaved text the drafts keep.</param>
	/// <param name="tabs">The tabs that show a restored document.</param>
	/// <param name="statusBar">Receives what the synchronizer could not keep and what a restore did.</param>
	/// <param name="dispatcher">Runs the timer of the synchronizer on the UI thread.</param>
	internal SampleDrafts(string draftsFolderPath, SampleDocuments documents, SampleTabs tabs, SampleStatusBar statusBar, IUiDispatcher dispatcher)
	{
		_documents = documents;
		_tabs = tabs;
		_statusBar = statusBar;

		_store = new DocumentDraftStore(documents.Coordinator.Documents, draftsFolderPath);

		_synchronizer = new DocumentDraftSynchronizer(
			coordinator: documents.Coordinator,
			drafts: _store,
			dispatcher,
			options: new DocumentDraftSynchronizerOptions { WriteDelay = TimeSpan.FromMilliseconds(500) }
		);

		_restorer = new DocumentDraftRestorer(documents.Coordinator, SampleEncodings.OpenOptions);

		_synchronizer.DraftFailed += (object? _, DraftFailedEventArgs e) =>
			dispatcher.Post(() => statusBar.Report($"A draft could not be kept: {e.Failure.Message}"));
	}

	/// <summary>Puts the drafts of the previous run back and reports what it did.</summary>
	/// <remarks>
	/// A file that changed since its draft was typed keeps the draft untouched, and the status
	/// line says so. Call it on the UI thread.
	/// </remarks>
	internal async Task RestoreAsync()
	{
		DocumentDraftReadResult found = await _store.ReadAllAsync();

		if (found.Failure is not null)
			_statusBar.Report($"The drafts could not be listed: {found.Failure.Message}");

		List<string> restored = [];
		List<string> kept = [];

		List<DocumentUri> obsolete = [];

		foreach (DocumentDraft draft in found.Drafts)
		{
			string name = SampleDocuments.DisplayNameOf(SampleDocuments.DocumentIdOf(draft.DocumentUri) ?? draft.DisplayName);

			if (draft.IsUntitled)
			{
				DocumentUri created = await RestoreUntitledAsync(draft);

				restored.Add(name);

				if (created != draft.DocumentUri)
					obsolete.Add(draft.DocumentUri);

				continue;
			}

			DocumentDraftRestoreResult result = await _restorer.RestoreAsync(draft);

			switch (result.Outcome)
			{
				case DocumentDraftRestoreOutcome.Restored:
					restored.Add(name);
					await _tabs.OpenAsync(draft.DocumentUri.LocalPath!, activate: false);
					break;

				case DocumentDraftRestoreOutcome.AlreadySaved:
					obsolete.Add(draft.DocumentUri);
					break;

				default:
					kept.Add($"{name} ({result.Outcome})");
					break;
			}
		}

		// The drafts of the restored documents are written again before the old files go, so a crash in between loses nothing.
		await _synchronizer.FlushAsync();

		foreach (DocumentUri documentUri in obsolete)
			await _store.DeleteAsync(documentUri);

		if (restored.Count > 0 || kept.Count > 0)
		{
			_statusBar.Report(
				$"Restored unsaved changes of {(restored.Count > 0 ? string.Join(", ", restored) : "no file")}"
					+ (kept.Count > 0 ? $"; kept the draft of {string.Join(", ", kept)}" : string.Empty)
			);
		}
	}

	/// <summary>Deletes every draft, because the user decided what became of the unsaved text.</summary>
	internal async Task ClearAsync()
	{
		_synchronizer.Dispose();

		DocumentDraftReadResult found = await _store.ReadAllAsync();

		foreach (DocumentDraft draft in found.Drafts)
		{
			DocumentDraftResult deleted = await _store.DeleteAsync(draft.DocumentUri);

			if (deleted.Outcome == DocumentDraftOutcome.Failed)
				_statusBar.Report($"A draft could not be deleted: {deleted.Failure?.Message}");
		}
	}

	/// <summary>Writes the pending drafts now.</summary>
	internal Task FlushAsync() => _synchronizer.FlushAsync();

	public void Dispose() => _synchronizer.Dispose();

	private async Task<DocumentUri> RestoreUntitledAsync(DocumentDraft draft)
	{
		SamplePane pane = await _tabs.NewUntitledAsync();
		DocumentUri created = SampleDocuments.UriOf(pane.FilePath);

		if (_documents.Coordinator.Documents.TryGetSnapshot(created, out DocumentSnapshot? snapshot))
			await _documents.Coordinator.ReplaceAsync(new DocumentReplaceRequest(snapshot.Identity, draft.Content, draft.FileFormat));

		return created;
	}
}
