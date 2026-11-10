using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.Lsp.Provider;

/// <summary>Commits a synchronization's content and leases to the tracked records and returns what mirrors it to the server.</summary>
/// <param name="syncRoot">The tracker's lock, which the commit takes for the state mutation.</param>
/// <param name="documents">The set of tracked records.</param>
/// <remarks>
/// <para>
/// The provider normalizes each document path once, as it enters the request pipeline, so the committer does not normalize again.
/// </para>
/// <para>
/// Content and version are committed when the directive is returned, before the caller sends the notification. A caller that fails
/// to deliver it must mark the tracked state, so the next synchronization does not compute incremental ranges against content the server
/// may not have: closed when the failure ends the session's view of the document, so the next synchronization emits a full open, or server content
/// unknown when a cancellation aborted the send, so the next one emits a full-text change.
/// </para>
/// <para>
/// The caller must serialize calls for the same document path, because each change range is computed against the content the previous call committed.
/// Out-of-order delivery or concurrent synchronization produces ranges for content the server never received; the returned version lets a caller
/// detect reordering.
/// </para>
/// </remarks>
internal sealed class DocumentSynchronizationCommitter(object syncRoot, TrackedDocumentSet documents)
{
	/// <summary>Synchronizes the tracked state for a document and returns the LSP action required to mirror it to the server.</summary>
	/// <param name="normalizedFilePath">The normalized local file path of the document.</param>
	/// <param name="content">The latest document content.</param>
	/// <param name="leases">The leases the synchronization acquires for the document.</param>
	/// <param name="includeChangeRange">
	/// Whether a content change computes an incremental change range; <see langword="false"/> skips the diff for full synchronization.
	/// </param>
	/// <param name="requestLease">
	/// The lease object that receives the acquired request lease;
	/// pass a fresh instance when, and only when, <see cref="DocumentLeaseKinds.Request"/> is set in <paramref name="leases"/>.
	/// </param>
	/// <param name="documentUri">
	/// The URI the host supplied, or <see langword="null"/> when the document is named by <paramref name="normalizedFilePath"/>.
	/// A new record takes it, and an existing record takes it when the synchronization acquires an open lease.
	/// </param>
	/// <param name="hostVersion">
	/// The host's version of <paramref name="content"/>, or <see langword="null"/> when the host stated none, as a request does. The record keeps
	/// it beside the version it tracks, and a synchronization that finds the text already tracked restates it for that text.
	/// </param>
	/// <returns>
	/// A commit whose directive is set when the server copy must be updated. Otherwise, the directive is <see langword="null"/>, which still records
	/// the requested leases and refreshes the access stamp, and the commit names the document when this synchronization took its first open lease.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="requestLease"/> is supplied without <see cref="DocumentLeaseKinds.Request"/>,
	/// or <see cref="DocumentLeaseKinds.Request"/> is set without a <paramref name="requestLease"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException"><paramref name="requestLease"/> was already bound or released.</exception>
	/// <remarks>
	/// Synchronization can create an idle server-open record when neither lease option is selected. The record is retained until explicitly closed
	/// or removed by trimming.
	/// </remarks>
	internal DocumentSynchronizationCommitResult Synchronize(
		string normalizedFilePath,
		string content,
		DocumentLeaseKinds leases,
		bool includeChangeRange,
		DocumentRequestLease? requestLease,
		DocumentUri? documentUri = null,
		long? hostVersion = null
	)
	{
		// The flags are translated once here; the rest of the method only needs the acquisition decisions.
		bool acquireOpenLease = (leases & DocumentLeaseKinds.Open) != 0;
		bool acquireRequestLease = (leases & DocumentLeaseKinds.Request) != 0;

		if (!acquireRequestLease && requestLease is not null)
		{
			throw new ArgumentException(
				"A request lease can only be supplied together with the DocumentLeaseKinds.Request flag.",
				nameof(requestLease)
			);
		}

		if (acquireRequestLease && requestLease is null)
		{
			// Without a lease object nothing can release the acquired lease, so the record would stay request-busy.
			throw new ArgumentException(
				"The DocumentLeaseKinds.Request flag requires the lease object that releases the acquisition.",
				nameof(requestLease)
			);
		}

		// Populated on the incremental-change path and consumed after the tracker lock is released; every other path
		// returns from inside the lock, so the locals are definitely assigned below.
		string previousContent;
		MirroredDocumentSnapshot changeSnapshot;

		lock (syncRoot)
		{
			if (acquireRequestLease && requestLease is not null && !requestLease.CanBind)
			{
				throw new InvalidOperationException(
					"The supplied document request lease was already bound or released; document request leases are single-use."
				);
			}

			if (!documents.TryGet(normalizedFilePath, out TrackedDocumentState? state))
			{
				state = new TrackedDocumentState(
					new TrackedDocumentDescriptor(
						FilePath: normalizedFilePath,
						Uri: FileUriConversion.FromPath(normalizedFilePath),
						content,
						Version: 1,
						IsOpen: true,
						OpenLeaseCount: acquireOpenLease ? 1 : 0,
						RequestLeaseCount: acquireRequestLease ? 1 : 0,
						LastAccessStamp: documents.NextAccessStamp(),
						documentUri,
						hostVersion
					)
				);

				if (acquireRequestLease)
					requestLease?.Bind(state);

				documents.Set(normalizedFilePath, state);
				return new(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Open, state.CreateSnapshot()));
			}

			if (acquireOpenLease)
			{
				documents.AcquireOpenLease(state);

				if (documentUri is not null)
					state.AdoptDocumentUri(documentUri);
			}

			if (acquireRequestLease)
			{
				documents.AcquireRequestLease(state);
				requestLease?.Bind(state);
			}

			state.SetLastAccessStamp(documents.NextAccessStamp());

			if (!state.IsOpen)
			{
				state.ReopenDocument(content, hostVersion);
				return new(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Open, state.CreateSnapshot()));
			}

			// The server may or may not have received a canceled change, so the tracked text is no base for a range. The whole text goes
			// out even when it equals the tracked text, which leaves the server with the tracked text whichever happened.
			bool serverContentUnknown = state.IsServerContentUnknown;

			if (serverContentUnknown || !string.Equals(state.Content, content, StringComparison.Ordinal))
			{
				previousContent = state.ReplaceContent(content, hostVersion);
				changeSnapshot = state.CreateSnapshot();

				if (serverContentUnknown || !includeChangeRange)
					return new(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Change, changeSnapshot));
			}
			else
			{
				if (hostVersion is { } restatedVersion)
					state.SetHostVersion(restatedVersion);

				// The server holds the text, so nothing is sent. A record that only requests held had no refresh yet, so the host's first
				// open lease on it hands the document to the caller, which announces it.
				return new(Directive: null, OpenedHeldDocument: acquireOpenLease && state.Leases.OpenLeaseCount == 1 ? state.CreateSnapshot() : null);
			}
		}

		// The incremental change range is computed outside the tracker lock: the inputs are immutable strings and the
		// computation reads no tracker state, so the lock only covers the state mutation above.
		TextIncrementalEdit change = TextIncrementalEditCalculator.Compute(previousContent, content);

		return new(
			new DocumentSynchronizationDirective(
				DocumentSynchronizationKind.Change,
				changeSnapshot,
				new DocumentChangeEdit(TextLineMap.GetPositionRange(previousContent, change.Range), Text: change.NewText)
			)
		);
	}
}
