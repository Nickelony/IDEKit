using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>A configurable view double for the tests of the coordinator's collaborators.</summary>
/// <remarks>
/// It exposes its subscriber count, its call counts and the arguments of its last calls.
/// A result property scripts what each member returns, a flag makes a member throw, and <see cref="OnMember"/> reports
/// every property read and method call, so a test exercises the isolation of a throwing view and checks
/// where the coordinator touches it. The event accessors are not reported.
/// </remarks>
internal class FakeDocumentView(string viewId = "view") : IDocumentView
{
	private EventHandler<ApplyRequestedEventArgs>? _applyRequested;
	private string _viewId = viewId;
	private DocumentKey? _documentKey;

	private bool _hasPendingEdits;
	private bool _hasConflict;

	public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested
	{
		add
		{
			OnAddHandler?.Invoke();

			if (ThrowOnAddHandler)
				throw new InvalidOperationException("The event accessor failed.");

			_applyRequested += value;
		}
		remove
		{
			if (ThrowOnRemoveHandler)
				throw new InvalidOperationException("The event accessor failed.");

			_applyRequested -= value;
		}
	}

	/// <summary>A callback that receives the name of each member the view serves, before the member runs.</summary>
	public Action<string>? OnMember { get; set; }

	/// <summary>
	/// An action that runs inside the event subscription, before the handler is added, so a test can interleave
	/// a detach.
	/// </summary>
	public Action? OnAddHandler { get; set; }

	public string ViewId
	{
		get
		{
			Visit(nameof(ViewId));
			return ThrowOnViewId ? throw new InvalidOperationException("The view id failed.") : _viewId;
		}
		set => _viewId = value;
	}

	public DocumentKey? DocumentKey
	{
		get
		{
			Visit(nameof(DocumentKey));
			return ThrowOnDocumentKey ? throw new InvalidOperationException("The document key failed.") : _documentKey;
		}
		set => _documentKey = value;
	}

	public bool HasPendingEdits
	{
		get
		{
			Visit(nameof(HasPendingEdits));
			return ThrowOnStateProbe ? throw new InvalidOperationException("The state probe failed.") : _hasPendingEdits;
		}
		set => _hasPendingEdits = value;
	}

	public bool HasConflict
	{
		get
		{
			Visit(nameof(HasConflict));
			return ThrowOnStateProbe ? throw new InvalidOperationException("The state probe failed.") : _hasConflict;
		}
		set => _hasConflict = value;
	}

	public bool ThrowOnViewId { get; set; }

	public bool ThrowOnDocumentKey { get; set; }

	public bool ThrowOnStateProbe { get; set; }

	public bool ThrowOnOpen { get; set; }

	public bool ThrowOnRefresh { get; set; }

	public bool ThrowOnAcknowledgeIdentity { get; set; }

	public bool ThrowOnAcknowledgeApply { get; set; }

	public bool ThrowOnClose { get; set; }

	public bool ThrowOnAddHandler { get; set; }

	public bool ThrowOnRemoveHandler { get; set; }

	public DocumentViewOpenResult OpenResult { get; set; } = new(DocumentViewOpenOutcome.Opened);

	public DocumentViewRefreshResult RefreshResult { get; set; } = new(DocumentViewRefreshOutcome.Refreshed);

	public DocumentViewIdentityResult IdentityResult { get; set; } = new(DocumentViewIdentityOutcome.Updated);

	public DocumentViewApplyResult ApplyResult { get; set; } = new(DocumentViewApplyOutcome.Applied);

	public int OpenCount { get; private set; }

	public int RefreshCount { get; private set; }

	public int CloseCount { get; private set; }

	public DocumentSnapshot? LastOpenSnapshot { get; private set; }

	public DocumentSnapshot? LastRefreshSnapshot { get; private set; }

	public DocumentViewIdentityChange? LastIdentityChange { get; private set; }

	public DocumentMutationResult? LastApplyResult { get; private set; }

	public int SubscriberCount => _applyRequested?.GetInvocationList().Length ?? 0;

	public ValueTask<DocumentViewOpenResult> OpenAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		Visit(nameof(OpenAsync));

		OpenCount++;
		LastOpenSnapshot = snapshot;

		if (ThrowOnOpen)
			throw new InvalidOperationException("The open failed.");

		_documentKey = snapshot.DocumentKey;
		return new ValueTask<DocumentViewOpenResult>(OpenResult);
	}

	public ValueTask<DocumentViewRefreshResult> RefreshAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		Visit(nameof(RefreshAsync));

		RefreshCount++;
		LastRefreshSnapshot = snapshot;

		return ThrowOnRefresh ? throw new InvalidOperationException("The refresh failed.") : new ValueTask<DocumentViewRefreshResult>(RefreshResult);
	}

	public ValueTask<DocumentViewIdentityResult> AcknowledgeIdentityAsync(
		DocumentViewIdentityChange change,
		CancellationToken cancellationToken = default
	)
	{
		Visit(nameof(AcknowledgeIdentityAsync));
		LastIdentityChange = change;

		return ThrowOnAcknowledgeIdentity
			? throw new InvalidOperationException("The identity acknowledgment failed.")
			: new ValueTask<DocumentViewIdentityResult>(IdentityResult);
	}

	public ValueTask<DocumentViewApplyResult> AcknowledgeApplyAsync(DocumentMutationResult result, CancellationToken cancellationToken = default)
	{
		Visit(nameof(AcknowledgeApplyAsync));
		LastApplyResult = result;

		return ThrowOnAcknowledgeApply
			? throw new InvalidOperationException("The apply acknowledgment failed.")
			: new ValueTask<DocumentViewApplyResult>(ApplyResult);
	}

	public ValueTask CloseAsync(CancellationToken cancellationToken = default)
	{
		Visit(nameof(CloseAsync));
		CloseCount++;

		if (ThrowOnClose)
			throw new InvalidOperationException("The close failed.");

		return ValueTask.CompletedTask;
	}

	private void Visit(string member) => OnMember?.Invoke(member);
}
