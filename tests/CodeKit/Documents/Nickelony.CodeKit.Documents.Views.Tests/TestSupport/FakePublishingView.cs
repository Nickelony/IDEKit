using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// Holds typed text back until the coordinator asks it to publish, as an editor view that publishes when typing pauses does.
internal sealed class FakePublishingView(string viewId) : IDocumentPublishingView
{
	private DocumentSnapshot? _synchronized;

	public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested;

	public event EventHandler? Edited;

	public string ViewId => viewId;

	public DocumentKey? DocumentKey => _synchronized?.DocumentKey;

	public bool HasPendingEdits => _synchronized is not null && Text != _synchronized.Content;

	public bool HasConflict => false;

	public string Text { get; private set; } = string.Empty;

	public bool ThrowOnPublish { get; set; }

	// Runs when the coordinator asks the view to publish, before the view raises its edits.
	public Action? OnPublish { get; set; }

	public void Type(string text)
	{
		Text = text;
		Edited?.Invoke(this, EventArgs.Empty);
	}

	public ValueTask PublishPendingEditsAsync(CancellationToken cancellationToken = default)
	{
		OnPublish?.Invoke();

		if (ThrowOnPublish)
			throw new InvalidOperationException("The view cannot publish.");

		if (HasPendingEdits && _synchronized is { } synchronized)
		{
			ApplyRequested?.Invoke(
				this,
				new ApplyRequestedEventArgs(new DocumentReplaceRequest(synchronized.Identity, Text, synchronized.FileFormat))
			);
		}

		return ValueTask.CompletedTask;
	}

	public ValueTask<DocumentViewOpenResult> OpenAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		Adopt(snapshot);
		return new ValueTask<DocumentViewOpenResult>(new DocumentViewOpenResult(DocumentViewOpenOutcome.Opened));
	}

	public ValueTask<DocumentViewRefreshResult> RefreshAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		Adopt(snapshot);
		return new ValueTask<DocumentViewRefreshResult>(new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Refreshed));
	}

	public ValueTask<DocumentViewIdentityResult> AcknowledgeIdentityAsync(
		DocumentViewIdentityChange change,
		CancellationToken cancellationToken = default
	)
	{
		_synchronized = change.Snapshot;
		return new ValueTask<DocumentViewIdentityResult>(new DocumentViewIdentityResult(DocumentViewIdentityOutcome.Updated));
	}

	public ValueTask<DocumentViewApplyResult> AcknowledgeApplyAsync(DocumentMutationResult result, CancellationToken cancellationToken = default)
	{
		if (result.Snapshot is { } snapshot)
			_synchronized = snapshot;

		return new ValueTask<DocumentViewApplyResult>(new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied));
	}

	public ValueTask CloseAsync(CancellationToken cancellationToken = default)
	{
		_synchronized = null;
		return ValueTask.CompletedTask;
	}

	private void Adopt(DocumentSnapshot snapshot)
	{
		_synchronized = snapshot;
		Text = snapshot.Content;
	}
}
