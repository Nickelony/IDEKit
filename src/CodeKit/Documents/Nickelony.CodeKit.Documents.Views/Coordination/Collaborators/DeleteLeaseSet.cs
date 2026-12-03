namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Holds the delete leases that one leased operation acquired, and releases the ones still held when it is disposed.
/// </summary>
/// <param name="coordinator">The coordinator that acquires and releases the leases.</param>
/// <remarks>
/// A view left leased would block every later synchronization, so disposing the set releases the leases
/// that are still held. A release takes each lease out of <see cref="AcquiredLeases"/> as it starts, so an operation
/// that released its leases and then faulted, or whose acquisition rollback already released them, leaves nothing to release
/// a second time.
/// </remarks>
internal sealed class DeleteLeaseSet(DeleteLeaseCoordinator coordinator) : IAsyncDisposable
{
	/// <summary>The leases this operation acquired and has not started to release.</summary>
	internal List<IDocumentDeleteLeaseView> AcquiredLeases { get; } = [];

	/// <summary>Releases whatever leases are still held.</summary>
	public async ValueTask DisposeAsync()
	{
		if (AcquiredLeases.Count == 0)
			return;

		await coordinator.ReleaseViaDispatchAsync(AcquiredLeases).ConfigureAwait(false);
	}
}
