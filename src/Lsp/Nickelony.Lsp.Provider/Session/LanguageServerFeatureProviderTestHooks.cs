namespace Nickelony.Lsp.Provider;

/// <summary>
/// Groups the internal observers of the nondeterministic points in a provider's startup path, in the release
/// of a request lease, and of the signals it announces.
/// </summary>
/// <remarks>
/// <para>
/// The hooks add no public surface. Production leaves every hook unset and the hook-guarded branches are skipped.
/// </para>
/// <para>
/// A test assigns an observer after construction, before the first operation reaches it.
/// </para>
/// </remarks>
internal sealed class LanguageServerFeatureProviderTestHooks
{
	/// <summary>
	/// The observer invoked as a caller reaches the provider's shared startup lock
	/// to wait for it, or <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A caller parked on the shared startup lock has no behavior-level oracle, so the observer provides
	/// a deterministic synchronization point for a contended startup.
	/// </remarks>
	internal Action? StartupLockWaitObserver { get; set; }

	/// <summary>
	/// The observer invoked as a document operation reaches its local-commit decision, before it tries
	/// the startup lock, or <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The decision runs concurrently with a recovering start, and the observer provides a deterministic point to run
	/// the start before the decision resolves, so a test can pin each ordering of the two.
	/// </remarks>
	internal Action? LocalCommitObserver { get; set; }

	/// <summary>
	/// The observer invoked with the URI a request release follows a moved record to, immediately before it completes
	/// the record's deferred close there, or <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The completion joins the lane of that document as the observer returns,
	/// so an operation the observer queues for the same document runs before it. A test uses that point to move
	/// the record once more, which no behavior-level oracle can time.
	/// </remarks>
	internal Action<DocumentUri>? PendingCloseFollowObserver { get; set; }

	/// <summary>
	/// The observer invoked with the URI of a document whose skipped update is about to check whether it still applies,
	/// or <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The check follows the settled start and precedes the update's place in the document's lane. A host call
	/// in between has no behavior-level oracle that times it, so the observer lets a test queue one at that point.
	/// </remarks>
	internal Action<DocumentUri>? UpdateRetryObserver { get; set; }

	/// <summary>
	/// The observer invoked after the features reacted to a document the server now holds in its current state,
	/// or <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The features learn of the same moment through the synchronized signal;
	/// the observer lets a test see which versions were announced. The refresh of a changed document may still be held
	/// back by <see cref="LanguageServerFeatureProviderOptions.RefreshDebounceDelay"/> when the observer runs.
	/// </remarks>
	internal Action<MirroredDocumentSnapshot>? DocumentSynchronizedObserver { get; set; }

	/// <summary>
	/// The observer invoked after the features reacted to an invalidated document, or <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The features learn of the same moment through the invalidated signal; the observer lets a test see
	/// which documents were announced.
	/// </remarks>
	internal Action<DocumentUri>? DocumentInvalidatedObserver { get; set; }

	/// <summary>
	/// The observer invoked after the features reacted to a document renamed to a new URI, or <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The features learn of the same moment through the renamed signal; the observer lets a test see which documents
	/// were announced.
	/// </remarks>
	internal Action<DocumentUri>? DocumentRenamedObserver { get; set; }
}
