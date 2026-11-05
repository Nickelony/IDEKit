using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// Holds typed text back until the coordinator asks it to publish, as an editor view that publishes when typing pauses does.
internal sealed class FakePublishingView(string viewId) : IDocumentPublishingView
{
	private DocumentSnapshot? _synchronized;

	public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested;

	public string ViewId => viewId;

	public DocumentKey? DocumentKey => _synchronized?.DocumentKey;

	public bool HasPendingEdits => _synchronized is not null && Text != _synchronized.Content;

	public bool HasConflict => false;

	public string Text { get; private set; } = string.Empty;

	public bool ThrowOnPublish { get; set; }

	// Runs when the coordinator asks the view to publish, before the view raises its edits.
	public Action? OnPublish { get; set; }

	public void Type(string text) => Text = text;

	public void PublishPendingEdits()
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
	}

	public DocumentViewOpenResult Open(DocumentSnapshot snapshot)
	{
		Adopt(snapshot);
		return new DocumentViewOpenResult(DocumentViewOpenOutcome.Opened);
	}

	public DocumentViewRefreshResult Refresh(DocumentSnapshot snapshot)
	{
		Adopt(snapshot);
		return new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Refreshed);
	}

	public DocumentViewIdentityResult AcknowledgeIdentity(DocumentViewIdentityChange change)
	{
		_synchronized = change.Snapshot;
		return new DocumentViewIdentityResult(DocumentViewIdentityOutcome.Updated);
	}

	public DocumentViewApplyResult AcknowledgeApply(DocumentMutationResult result)
	{
		if (result.Snapshot is { } snapshot)
			_synchronized = snapshot;

		return new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied);
	}

	public void Close() => _synchronized = null;

	private void Adopt(DocumentSnapshot snapshot)
	{
		_synchronized = snapshot;
		Text = snapshot.Content;
	}
}
