using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Reloading;

/// <summary>
/// Reloads the tracked documents whose files changed on disk, one file and one pass at a time, prompting the host
/// only for conflicts.
/// </summary>
/// <typeparam name="TDecision">
/// The host-neutral value that <see cref="FileReloadHooks{TDecision}.DecideConflictAsync"/>
/// produces and <see cref="FileReloadHooks{TDecision}.ResolveConflictAsync"/> receives. The coordinator passes
/// it through unread, so what a <see langword="default"/> or <see langword="null"/> decision means is the
/// convention of the host's resolver.
/// </typeparam>
/// <remarks>
/// A watcher that awaits a pass inside its dispatch stalls
/// while a conflict prompt is open, and counts a throwing hook as a failed dispatch, so it queues the paths and starts
/// the pass without awaiting it, which <see cref="StartProcessingQueuedFilesAsync"/> does while it observes the pass. A
/// hook must not await the pass it runs in, because that pass waits for the hook. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreConcurrencyGuide.md#reload-coordination">document store concurrency guide</see>
/// describes the passes and the threads that the hooks run on.
/// </remarks>
public sealed class FileReloadCoordinator<TDecision>
{
	private readonly object _lock = new();
	private readonly FileReloadHooks<TDecision> _hooks;
	private readonly IDocumentReader _documents;
	private readonly Queue<string> _pendingFileReloads = new();
	private readonly HashSet<string> _queuedPaths;

	private TaskCompletionSource? _pass;

	/// <summary>
	/// Creates a coordinator that reloads the documents of <paramref name="documents"/>
	/// through <paramref name="hooks"/>.
	/// </summary>
	/// <param name="documents">
	/// The store whose documents the hooks reload; its identity policy decides which queued paths are duplicates,
	/// and it tells which paths it tracks.
	/// </param>
	/// <param name="hooks">Reload a document, decide and resolve a conflict, and report a failed reload.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documents"/> or <paramref name="hooks"/> is <see langword="null"/>,
	/// or <see cref="FileReloadHooks{TDecision}.ResolveConflictAsync"/> is supplied
	/// while <see cref="FileReloadHooks{TDecision}.DecideConflictAsync"/> is <see langword="null"/>.
	/// </exception>
	public FileReloadCoordinator(IDocumentReader documents, FileReloadHooks<TDecision> hooks)
	{
		ArgumentNullException.ThrowIfNull(documents);
		ArgumentNullException.ThrowIfNull(hooks);

		// The decision callback is only consumed by a resolver, so it is required only when one is supplied.
		if (hooks.ResolveConflictAsync is not null)
			ArgumentNullException.ThrowIfNull(hooks.DecideConflictAsync);

		_hooks = hooks;
		_documents = documents;
		_queuedPaths = new HashSet<string>(new FilePathComparer(documents.Options.IdentityPolicy.Comparer));
	}

	/// <summary>Whether a pass runs.</summary>
	public bool IsRunning
	{
		get
		{
			lock (_lock)
				return _pass is not null;
		}
	}

	/// <summary>The number of paths waiting for a pass, including the path a running pass is reloading.</summary>
	public int PendingFileCount
	{
		get
		{
			lock (_lock)
				return _pendingFileReloads.Count;
		}
	}

	/// <summary>
	/// Queues files for a reload; blank paths and paths already queued under the store's identity policy are ignored.
	/// </summary>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="filePaths"/> or one of its paths is <see langword="null"/>.
	/// </exception>
	public void QueueFiles(IEnumerable<string> filePaths)
	{
		ArgumentNullException.ThrowIfNull(filePaths);

		lock (_lock)
		{
			foreach (string filePath in filePaths)
			{
				ArgumentNullException.ThrowIfNull(filePath, nameof(filePaths));

				if (!string.IsNullOrWhiteSpace(filePath) && _queuedPaths.Add(filePath))
					_pendingFileReloads.Enqueue(filePath);
			}
		}
	}

	/// <summary>
	/// Reloads the queued files, starting a pass or joining the one that runs, and completes when the pass has drained
	/// the queue.
	/// </summary>
	/// <param name="cancellationToken">
	/// A token that cancels the pass before its next file when this call starts it, and that stops only the wait
	/// when the call joins a pass.
	/// </param>
	/// <exception cref="OperationCanceledException">
	/// The pass or the wait was canceled; the files not reloaded yet stay queued.
	/// </exception>
	/// <remarks>
	/// Reloaded, unchanged and missing-file results are not reported as failures.
	/// Only <see cref="DocumentConflictResolutionOutcome.ResolvedWithDisk"/>
	/// or <see cref="DocumentConflictResolutionOutcome.ResolvedWithLogical"/> resolves a conflict;
	/// any other outcome, including <see langword="null"/>, is reported as the original conflict result.
	/// A <see cref="DocumentReloadOutcome.Canceled"/> result, for example of a disposed store,
	/// stops the pass without being a failure, and a hook exception faults the pass; both leave the file and the files
	/// after it queued.
	/// </remarks>
	public Task ProcessQueuedFilesAsync(CancellationToken cancellationToken = default)
	{
		(Task pass, bool started) = StartOrJoinPass(cancellationToken);

		return started ? pass : pass.WaitAsync(cancellationToken);
	}

	/// <summary>
	/// Starts a pass over the queued files or joins the running one, and observes a pass that it started, so its fault
	/// reaches <see cref="FileReloadHooks{TDecision}.ReportPassFaultAsync"/>.
	/// </summary>
	/// <param name="cancellationToken">
	/// A token that cancels the pass before its next file when this call starts it; a call that joins a running pass
	/// ignores it and completes when that pass ends.
	/// </param>
	/// <returns>
	/// A task that completes once the pass has ended and its fault, if any, was reported; it never faults (an
	/// <see cref="OutOfMemoryException"/> excepted), and a host that does not wait for the pass ignores it, while a
	/// host that shuts down awaits it.
	/// </returns>
	/// <remarks>
	/// <para>
	/// A watcher dispatch calls it after it queued the paths, so the dispatch neither waits for a conflict prompt nor
	/// counts a failing pass as a failed dispatch. A dispatch must not return the task, because it completes when the
	/// pass ends, conflict prompt included. The member replaces a host's own wrapper that awaits
	/// <see cref="ProcessQueuedFilesAsync"/> and catches. A pass that was canceled is not a fault, and its files stay
	/// queued.
	/// </para>
	/// <para>
	/// Without <see cref="FileReloadHooks{TDecision}.ReportPassFaultAsync"/> the fault of the pass is dropped, with the
	/// files that it had not reloaded queued for the next pass. A call that finds a pass running starts none and
	/// reports nothing, because the caller that started that pass receives its fault; its task completes when that
	/// pass ends.
	/// </para>
	/// </remarks>
	public Task StartProcessingQueuedFilesAsync(CancellationToken cancellationToken = default)
	{
		(Task pass, bool started) = StartOrJoinPass(cancellationToken);

		return ObservePassAsync(pass, reportFault: started, cancellationToken);
	}

	// The pass starts on the caller's thread, outside the lock, so a host whose hooks need its UI thread calls from there.
	private (Task Pass, bool Started) StartOrJoinPass(CancellationToken cancellationToken)
	{
		TaskCompletionSource pass;

		lock (_lock)
		{
			if (_pass is not null)
				return (_pass.Task, Started: false);

			_pass = pass = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}

		_ = RunPassAsync(pass, cancellationToken);

		return (pass.Task, Started: true);
	}

	// Observes the pass that nobody awaits, so its fault never surfaces as an unobserved task exception.
	private async Task ObservePassAsync(Task pass, bool reportFault, CancellationToken cancellationToken)
	{
		try
		{
			await pass.ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// A canceled pass is no fault: its files stay queued for the next pass.
		}
		catch (Exception exception) when (reportFault && exception is not OutOfMemoryException && _hooks.ReportPassFaultAsync is { } reportPassFaultAsync)
		{
			try
			{
				await reportPassFaultAsync(exception, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception reportException) when (reportException is not OutOfMemoryException)
			{
				// The report runs where nothing is left to receive its exception, so a throwing report is dropped.
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// No hook reports the fault, or this call only joined the pass, which leaves its files queued for the next pass.
		}
	}

	// Ends with the pass completed, canceled or faulted, so it never throws itself.
	private async Task RunPassAsync(TaskCompletionSource pass, CancellationToken cancellationToken)
	{
		try
		{
			while (true)
			{
				string filePath;

				lock (_lock)
				{
					// The empty check and the end of the pass are one step, so a path queued after it starts the next pass.
					if (!_pendingFileReloads.TryPeek(out string? next))
					{
						_pass = null;
						pass.TrySetResult();

						return;
					}

					// The path stays at the front until it is reloaded, but its duplicate marker goes, so a change the reload itself causes is
					// queued again behind it instead of being dropped.
					filePath = next;
					_queuedPaths.Remove(filePath);
				}

				cancellationToken.ThrowIfCancellationRequested();

				if (
					DocumentFileConversion.TryCreate(filePath, out DocumentUri? documentUri)
					&& _documents.TryGetSnapshot(documentUri, out _)
					&& await ProcessFileAsync(filePath, cancellationToken).ConfigureAwait(false)
				)
				{
					// A canceled reload stops the pass instead of being reported as a failure; a canceled token throws.
					cancellationToken.ThrowIfCancellationRequested();
					EndInterruptedPass();
					pass.TrySetResult();

					return;
				}

				lock (_lock)
					_pendingFileReloads.Dequeue();
			}
		}
		catch (OperationCanceledException exception)
		{
			EndInterruptedPass();
			pass.TrySetCanceled(exception.CancellationToken);
		}
		catch (Exception exception)
		{
			EndInterruptedPass();
			pass.TrySetException(exception);
		}
	}

	// Restores the invariant that a path is marked exactly while it is queued, keeping one entry per path: a path queued again while its
	// own reload threw would otherwise appear twice and be reloaded twice by the next pass.
	private void EndInterruptedPass()
	{
		lock (_lock)
		{
			string[] remainingPaths = [.. _pendingFileReloads];

			_pendingFileReloads.Clear();
			_queuedPaths.Clear();

			foreach (string filePath in remainingPaths)
			{
				if (_queuedPaths.Add(filePath))
					_pendingFileReloads.Enqueue(filePath);
			}

			_pass = null;
		}
	}

	// Returns true when the pass must stop without reporting a failure: a result whose outcome is Canceled is not a per-file failure.
	private async Task<bool> ProcessFileAsync(string filePath, CancellationToken cancellationToken)
	{
		DocumentReloadResult result = await _hooks.ReloadDocumentAsync(filePath, cancellationToken).ConfigureAwait(false);

		if (result.Outcome is DocumentReloadOutcome.Reloaded or DocumentReloadOutcome.Unchanged or DocumentReloadOutcome.FileMissing)
			return false;

		if (result.Outcome == DocumentReloadOutcome.Canceled)
			return true;

		// The decision callback exists to feed a resolution decision, so it is skipped when no resolver
		// consumes the answer: asking for a decision that is then discarded would confuse the user.
		if (
			result.Outcome == DocumentReloadOutcome.ExternalFileConflict
			&& _hooks.ResolveConflictAsync is { } resolveConflictAsync
			&& _hooks.DecideConflictAsync is { } decideConflictAsync
		)
		{
			TDecision choice = await decideConflictAsync(result, cancellationToken).ConfigureAwait(false);
			DocumentConflictResolutionResult? resolution = await resolveConflictAsync(result, choice, cancellationToken).ConfigureAwait(false);

			if (resolution is not null && _hooks.ReportResolutionAsync is { } reportResolutionAsync)
				await reportResolutionAsync(resolution, cancellationToken).ConfigureAwait(false);

			if (resolution?.Outcome is DocumentConflictResolutionOutcome.ResolvedWithDisk or DocumentConflictResolutionOutcome.ResolvedWithLogical)
				return false;
		}

		if (_hooks.ReportReloadFailureAsync is { } reportReloadFailureAsync)
			await reportReloadFailureAsync(result, cancellationToken).ConfigureAwait(false);

		return false;
	}

	// Two spellings of a path are one entry when they name one document under the identity policy; a path that names no document is
	// compared as text, so it is still queued once.
	private sealed class FilePathComparer(DocumentUriComparer comparer) : IEqualityComparer<string>
	{
		public bool Equals(string? x, string? y)
		{
			if (x is null || y is null)
				return ReferenceEquals(x, y);

			if (TryCreate(x, out DocumentUri? left) && TryCreate(y, out DocumentUri? right))
				return comparer.Equals(left, right);

			return string.Equals(x, y, StringComparison.Ordinal);
		}

		public int GetHashCode(string obj) =>
			TryCreate(obj, out DocumentUri? uri) ? comparer.GetHashCode(uri) : StringComparer.Ordinal.GetHashCode(obj);

		private static bool TryCreate(string path, [NotNullWhen(true)] out DocumentUri? documentUri) =>
			DocumentFileConversion.TryCreate(path, out documentUri);
	}
}
