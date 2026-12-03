using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Synchronization;

/// <summary>
/// Mirrors the documents that have an attached view to a synchronization target, such as a language server.
/// </summary>
/// <remarks>
/// <para>
/// A document opens on the target when its first view attaches, updates on each change of its text,
/// renames when its URI changes, saves when a document save writes its text to the file, and closes when its last view
/// detaches or a delete or a stop closes it. The target therefore holds one copy however many views show the document.
/// A rename from an included URI to an excluded one closes the document, and the reverse opens it. Each open,
/// update and rename passes the store version of the text, so an edit the target answers with names the version
/// <see cref="Editing.WorkspaceEditApplier"/> compares.
/// </para>
/// <para>
/// The synchronizer handles <see cref="IDocumentViewCoordinator.AttachedDocumentChanged"/>, which the coordinator
/// raises on its dispatcher, so create and dispose it on the dispatcher thread.
/// </para>
/// </remarks>
public sealed class DocumentSynchronizer : IDisposable
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly IDocumentSynchronizationTarget _target;
	private readonly Func<DocumentUri, bool>? _includes;

	// The document key survives a rename, so a late change of a renamed document still finds the copy it belongs to.
	private readonly Dictionary<DocumentKey, (DocumentUri DocumentUri, long Version)> _opened = [];

	private bool _isDisposed;

	/// <param name="coordinator">The coordinator whose attached documents the target mirrors.</param>
	/// <param name="target">The target that receives the documents.</param>
	/// <param name="includes">
	/// Decides by document URI whether the target takes a document, or <see langword="null"/> to take every document.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="coordinator"/> or <paramref name="target"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The documents that already have an attached view open on the target before the constructor returns.
	/// </remarks>
	public DocumentSynchronizer(IDocumentViewCoordinator coordinator, IDocumentSynchronizationTarget target, Func<DocumentUri, bool>? includes = null)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(target);

		_coordinator = coordinator;
		_target = target;
		_includes = includes;

		coordinator.AttachedDocumentChanged += HandleAttachedDocumentChanged;

		// The coordinator's own snapshots carry the document keys, so a URI that a rename vacated and an open reused cannot open the wrong document. An
		// open the coordinator has not raised yet finds its document open already, and a change it has not raised yet is no newer than the snapshot.
		foreach (DocumentSnapshot snapshot in coordinator.AttachedDocuments)
			Open(snapshot);
	}

	/// <summary>
	/// Unsubscribes from the coordinator and closes every document the synchronizer opened on the target.
	/// </summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_coordinator.AttachedDocumentChanged -= HandleAttachedDocumentChanged;

		foreach ((DocumentUri documentUri, _) in _opened.Values)
			_target.CloseDocument(documentUri);

		_opened.Clear();
	}

	private void HandleAttachedDocumentChanged(object? sender, AttachedDocumentChangedEventArgs eventArgs)
	{
		if (_isDisposed)
			return;

		switch (eventArgs.Kind)
		{
			case AttachedDocumentChangeKind.Opened:
				Open(eventArgs.Snapshot);
				break;

			case AttachedDocumentChangeKind.ContentChanged:
				Update(eventArgs.Snapshot);
				break;

			case AttachedDocumentChangeKind.Renamed:
				Rename(eventArgs.Snapshot);
				break;

			case AttachedDocumentChangeKind.Saved:
				Save(eventArgs.Snapshot);
				break;

			case AttachedDocumentChangeKind.Closed:
				Close(eventArgs.Snapshot.DocumentKey);
				break;
		}
	}

	private bool Includes(DocumentUri documentUri) => _includes?.Invoke(documentUri) ?? true;

	private void Open(DocumentSnapshot snapshot)
	{
		if (_opened.ContainsKey(snapshot.DocumentKey) || !Includes(snapshot.DocumentUri))
			return;

		_target.OpenDocument(snapshot.DocumentUri, snapshot.Content, snapshot.Version);
		_opened.Add(snapshot.DocumentKey, (snapshot.DocumentUri, snapshot.Version));
	}

	// A change no newer than the text the target holds arrived after the constructor read a newer snapshot, so it is skipped.
	private void Update(DocumentSnapshot snapshot)
	{
		if (!_opened.TryGetValue(snapshot.DocumentKey, out (DocumentUri DocumentUri, long Version) opened) || snapshot.Version <= opened.Version)
			return;

		_target.UpdateDocument(opened.DocumentUri, snapshot.Content, snapshot.Version);
		_opened[snapshot.DocumentKey] = (opened.DocumentUri, snapshot.Version);
	}

	// The content change that announced the saved text came before the save, so the target holds that text.
	private void Save(DocumentSnapshot snapshot)
	{
		if (_opened.TryGetValue(snapshot.DocumentKey, out (DocumentUri DocumentUri, long Version) opened))
			_target.MarkDocumentSaved(opened.DocumentUri);
	}

	private void Rename(DocumentSnapshot snapshot)
	{
		if (!_opened.TryGetValue(snapshot.DocumentKey, out (DocumentUri DocumentUri, long Version) opened))
		{
			Open(snapshot);
			return;
		}

		if (snapshot.Version <= opened.Version)
			return;

		if (Includes(snapshot.DocumentUri))
		{
			_target.RenameDocument(
				oldDocumentUri: opened.DocumentUri,
				newDocumentUri: snapshot.DocumentUri,
				documentText: snapshot.Content,
				documentVersion: snapshot.Version
			);

			_opened[snapshot.DocumentKey] = (snapshot.DocumentUri, snapshot.Version);
		}
		else
		{
			_opened.Remove(snapshot.DocumentKey);
			_target.CloseDocument(opened.DocumentUri);
		}
	}

	private void Close(DocumentKey documentKey)
	{
		if (_opened.Remove(documentKey, out (DocumentUri DocumentUri, long Version) opened))
			_target.CloseDocument(opened.DocumentUri);
	}
}
