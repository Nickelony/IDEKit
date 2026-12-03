namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// A <see cref="FakeDocumentView"/> that also supports the delete lease, with a configurable result
/// for each lease call.
/// </summary>
internal sealed class FakeLeaseDocumentView(string viewId = "view") : FakeDocumentView(viewId), IDocumentDeleteLeaseView
{
	public DocumentViewDeleteLeaseResult AcquireLeaseResult { get; set; } = new(DocumentViewDeleteLeaseOutcome.Acquired);

	public DocumentViewDeleteLeaseResult ReleaseLeaseResult { get; set; } = new(DocumentViewDeleteLeaseOutcome.Released);

	public bool ThrowOnAcquireLease { get; set; }

	public bool ThrowOnReleaseLease { get; set; }

	public int AcquireLeaseCount { get; private set; }

	public int ReleaseLeaseCount { get; private set; }

	/// <summary>
	/// Runs when <see cref="ReleaseDeleteLeaseAsync"/> starts, so a test observes the state of the coordinator
	/// at that moment.
	/// </summary>
	public Action? OnReleaseLease { get; set; }

	public ValueTask<DocumentViewDeleteLeaseResult> AcquireDeleteLeaseAsync(CancellationToken cancellationToken = default)
	{
		AcquireLeaseCount++;

		return ThrowOnAcquireLease
			? throw new InvalidOperationException("The lease acquisition failed.")
			: new ValueTask<DocumentViewDeleteLeaseResult>(AcquireLeaseResult);
	}

	public ValueTask<DocumentViewDeleteLeaseResult> ReleaseDeleteLeaseAsync(CancellationToken cancellationToken = default)
	{
		ReleaseLeaseCount++;
		OnReleaseLease?.Invoke();

		return ThrowOnReleaseLease
			? throw new InvalidOperationException("The lease release failed.")
			: new ValueTask<DocumentViewDeleteLeaseResult>(ReleaseLeaseResult);
	}
}
