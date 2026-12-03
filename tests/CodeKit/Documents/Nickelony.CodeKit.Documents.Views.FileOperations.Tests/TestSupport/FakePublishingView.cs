using Nickelony.CodeKit.Documents.Views;

namespace Nickelony.CodeKit.Documents.Views.FileOperations.Tests;

// A view that holds typed text back until the coordinator asks it to publish, remembers the identity it was told, and records that it was closed.
internal sealed class FakePublishingView(string viewId) : IDocumentPublishingView, IDocumentDeleteLeaseView
{
	private DocumentSnapshot? _synchronized;

	public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested;

	public event EventHandler? Edited;

	public string ViewId => viewId;

	public DocumentKey? DocumentKey => _synchronized?.DocumentKey;

	public bool HasPendingEdits => _synchronized is not null && Text != _synchronized.Content;

	public bool HasConflict => false;

	public string Text { get; private set; } = string.Empty;

	public bool IsClosed { get; private set; }

	/// <summary>
	/// Whether the view fails to acquire its delete lease, as a view that cannot let go of its file does.
	/// </summary>
	public bool RefusesLease { get; init; }

	/// <summary>
	/// The path the view was last told its document has, or <see langword="null"/> before it showed one.
	/// </summary>
	public string? DocumentPath => _synchronized?.DocumentUri.LocalPath;

	public void Type(string text)
	{
		Text = text;
		Edited?.Invoke(this, EventArgs.Empty);
	}

	public ValueTask<DocumentViewDeleteLeaseResult> AcquireDeleteLeaseAsync(CancellationToken cancellationToken = default) =>
		new(new DocumentViewDeleteLeaseResult(RefusesLease ? DocumentViewDeleteLeaseOutcome.Failed : DocumentViewDeleteLeaseOutcome.Acquired));

	public ValueTask<DocumentViewDeleteLeaseResult> ReleaseDeleteLeaseAsync(CancellationToken cancellationToken = default) =>
		new(new DocumentViewDeleteLeaseResult(DocumentViewDeleteLeaseOutcome.Released));

	public ValueTask PublishPendingEditsAsync(CancellationToken cancellationToken = default)
	{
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
		IsClosed = true;
		_synchronized = null;

		return ValueTask.CompletedTask;
	}

	private void Adopt(DocumentSnapshot snapshot)
	{
		_synchronized = snapshot;
		Text = snapshot.Content;
	}
}
