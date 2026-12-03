namespace Nickelony.Lsp.Provider;

/// <summary>
/// Serializes per-document operations, coalesces pending latest-only updates, runs exclusive operations
/// on one or two documents, and orders the calls that wait for the connection before they join a lane.
/// </summary>
/// <remarks>
/// The scheduler queues each operation
/// on the lanes of an <see cref="OperationLaneTracker"/>, keeps the registrations of the latest-only updates
/// in a <see cref="LatestUpdateTracker"/>, keeps the places of the waiting calls in a <see cref="CallOrderTracker"/>,
/// and rejects flow-local re-entrancy through an <see cref="OperationReentrancyGate"/>, so a queued delegate
/// cannot deadlock against itself. The trackers share the scheduler's lock.
/// </remarks>
internal sealed class DocumentOperationScheduler
{
	// The lanes, the latest-update registrations and the call reservations are guarded by _syncRoot, which the trackers share.
	private readonly object _syncRoot = new();

	private readonly DocumentUriComparer _comparer;
	private readonly OperationLaneTracker _lanes;
	private readonly LatestUpdateTracker _latestUpdates;
	private readonly CallOrderTracker _callOrder;
	private readonly OperationReentrancyGate _reentrancy = new();

	/// <param name="options">
	/// The provider options whose document identity decides which spellings of a URI share a lane,
	/// or <see langword="null"/> for the defaults.
	/// </param>
	internal DocumentOperationScheduler(LanguageServerFeatureProviderOptions? options = null)
	{
		DocumentIdentityPolicy identityPolicy = LanguageServerFeatureProviderOptions.GetIdentityPolicy(options);

		_comparer = identityPolicy.Comparer;
		_lanes = new OperationLaneTracker(_syncRoot, identityPolicy);
		_latestUpdates = new LatestUpdateTracker(_syncRoot, identityPolicy);
		_callOrder = new CallOrderTracker(_syncRoot, identityPolicy);
	}

	/// <summary>The number of documents that hold a reservation not yet complete.</summary>
	/// <remarks>
	/// A test reads it to see that a finished call leaves nothing behind; production code never branches on it.
	/// </remarks>
	internal int ReservedCallDocumentCount => _callOrder.ReservedDocumentCount;

	/// <summary>Reserves the next place among the calls on a document, in the order the host made them.</summary>
	/// <returns>The reservation, which the call completes on every exit path.</returns>
	/// <remarks>
	/// The call reserves before it waits for the connection and joins a lane only after the reservations
	/// before it are complete, so a call that reaches its lane late never lands behind a call the host made after it.
	/// </remarks>
	internal CallOrderTracker.CallReservation ReserveCall(DocumentUri documentUri)
	{
		lock (_syncRoot)
			return _callOrder.Reserve([documentUri]);
	}

	/// <summary>Reserves the next place among the calls on two documents, in the order the host made them.</summary>
	/// <returns>
	/// The reservation, which waits behind the calls on both documents and holds both until it completes.
	/// </returns>
	internal CallOrderTracker.CallReservation ReserveCall(DocumentUri firstDocumentUri, DocumentUri secondDocumentUri)
	{
		DocumentUri[] documentUris = OrderAffectedDocuments(firstDocumentUri, secondDocumentUri);

		lock (_syncRoot)
			return _callOrder.Reserve(documentUris);
	}

	/// <summary>
	/// Registers one operation node on the lanes the operation joins and returns the caller-facing task.
	/// </summary>
	/// <remarks>
	/// The node joins the lane of each document in <paramref name="documentUris"/>,
	/// which are distinct and in a deterministic order, and the lane every exclusive operation
	/// shares when <paramref name="joinsExclusiveLane"/> is set. It waits for the tails the lanes held at registration
	/// time and then becomes their new tail, so later work on those lanes observes it as its predecessor.
	/// The node only starts once this call released <see cref="_syncRoot"/>.
	/// </remarks>
	private Task<TResult> EnqueueOperationAsync<TResult>(
		DocumentUri[] documentUris,
		bool joinsExclusiveLane,
		Func<CancellationToken, Task<TResult>> operationAsync,
		CancellationToken cancellationToken
	)
	{
		var completionSource = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		var node = new OperationLaneTracker.LaneNode();

		try
		{
			lock (_syncRoot)
			{
				OperationLaneTracker.OperationLane[] lanes = _lanes.Capture(documentUris, joinsExclusiveLane);
				var predecessors = new Task[lanes.Length];

				for (int i = 0; i < lanes.Length; i++)
					predecessors[i] = lanes[i].TailTask;

				node._completion = RunOperationNodeAsync(
					node,
					predecessors,
					activeContext: new OperationReentrancyGate.ActiveDocumentContext(documentUris),
					operationAsync,
					completionSource,
					cancellationToken,
					onCompleted: () => _lanes.Release(lanes, node)
				);

				_lanes.Append(lanes, node);
			}
		}
		finally
		{
			node.Release();
		}

		return completionSource.Task;
	}

	/// <summary>Awaits a queued operation while suppressing its failure so later operations can continue.</summary>
	private static async Task WaitForOperationAsync(Task queuedOperation)
	{
		try
		{
			await queuedOperation.ConfigureAwait(false);
		}
		catch (Exception)
		{
			// A predecessor is a lane node task, and a node reports its operation's failure to its own caller through its completion
			// source, so the only fault the task can still carry comes from its own bookkeeping, which this node cannot act on. The
			// scheduler has no logger, and the nodes behind the predecessor must still run.
		}
	}

	/// <summary>
	/// Waits until the enqueuing call released the scheduler lock and the predecessor operations settled,
	/// suppressing their failures so later operations can continue.
	/// </summary>
	private static async Task WaitForPredecessorsAsync(Task startGate, Task[] predecessors)
	{
		// The enqueuing call completes the gate only after it released the scheduler lock, so the delegate never
		// starts while that lock is held.
		await startGate.ConfigureAwait(false);

		for (int i = 0; i < predecessors.Length; i++)
			await WaitForOperationAsync(predecessors[i]).ConfigureAwait(false);
	}

	/// <inheritdoc cref="OperationReentrancyGate.RunDetached"/>
	internal void RunDetachedFromActiveContext(Action action) => _reentrancy.RunDetached(action);

	/// <summary>
	/// Runs a queued operation after the predecessor operations settled and reports the result to the caller's
	/// completion source.
	/// </summary>
	private async Task RunOperationNodeAsync<TResult>(
		OperationLaneTracker.LaneNode node,
		Task[] predecessors,
		OperationReentrancyGate.ActiveDocumentContext activeContext,
		Func<CancellationToken, Task<TResult>> operationAsync,
		TaskCompletionSource<TResult> completionSource,
		CancellationToken cancellationToken,
		Action? onCompleted = null
	)
	{
		try
		{
			await WaitForPredecessorsAsync(node._startGate.Task, predecessors).ConfigureAwait(false);

			cancellationToken.ThrowIfCancellationRequested();

			TResult result = await _reentrancy.RunAsync(activeContext, () => operationAsync(cancellationToken)).ConfigureAwait(false);
			completionSource.TrySetResult(result);
		}
		// Cancellation is reported as canceled when it targets the caller's token or when the caller's token
		// observed cancellation, even if a delegate linked a token of its own; other faults stay faults.
		catch (OperationCanceledException exception)
			when (exception.CancellationToken == cancellationToken || cancellationToken.IsCancellationRequested)
		{
			completionSource.TrySetCanceled(cancellationToken);
		}
		catch (Exception exception)
		{
			completionSource.TrySetException(exception);
		}
		finally
		{
			onCompleted?.Invoke();
		}
	}

	/// <summary>Enqueues an operation behind the current lane for the specified document.</summary>
	/// <exception cref="InvalidOperationException">
	/// The caller executes inside a queued scheduler operation and must queue the operation after awaiting it instead.
	/// </exception>
	internal Task<TResult> EnqueuePerDocumentAsync<TResult>(
		DocumentUri documentUri,
		Func<CancellationToken, Task<TResult>> operationAsync,
		CancellationToken cancellationToken
	)
	{
		_reentrancy.EnsureNotInside(nameof(EnqueuePerDocumentAsync));
		return EnqueueOperationAsync(documentUris: [documentUri], joinsExclusiveLane: false, operationAsync, cancellationToken);
	}

	/// <summary>
	/// Enqueues an exclusive operation for one or two documents so later work on those documents cannot run
	/// until the exclusive operation has finished.
	/// </summary>
	/// <exception cref="InvalidOperationException">
	/// The caller executes inside a queued scheduler operation and must queue the exclusive operation after awaiting
	/// it instead.
	/// </exception>
	/// <remarks>
	/// The exclusive operation joins the lane that every exclusive operation shares, so exclusive operations
	/// run one at a time in the order they were queued while per-document work on unaffected documents stays ungated.
	/// Repeated spellings of the same document collapse into one affected document, and the affected documents
	/// are claimed in a deterministic order.
	/// </remarks>
	internal Task<TResult> EnqueueExclusivePerDocumentAsync<TResult>(
		DocumentUri firstDocumentUri,
		DocumentUri secondDocumentUri,
		Func<CancellationToken, Task<TResult>> operationAsync,
		CancellationToken cancellationToken
	)
	{
		_reentrancy.EnsureNotInside(nameof(EnqueueExclusivePerDocumentAsync));

		return EnqueueOperationAsync(
			documentUris: OrderAffectedDocuments(firstDocumentUri, secondDocumentUri),
			joinsExclusiveLane: true,
			operationAsync,
			cancellationToken
		);
	}

	/// <summary>Drops a repeated affected document and orders the remaining documents deterministically.</summary>
	/// <remarks>
	/// Two spellings of the same document (a canonical path and an aliased one, for example)
	/// collapse into one document, so an operation that names the same document twice claims - and waits for -
	/// a single lane. Ordering the documents by the comparer that keys the lanes makes an operation claim overlapping
	/// lanes in the same sequence whatever order the caller passed them in, because equality, hash code and order read
	/// one comparison key.
	/// </remarks>
	private DocumentUri[] OrderAffectedDocuments(DocumentUri first, DocumentUri second)
	{
		if (_comparer.Equals(first, second))
			return [first];

		DocumentUri[] affectedDocuments = [first, second];
		Array.Sort(affectedDocuments, _comparer);

		return affectedDocuments;
	}

	/// <summary>
	/// Replaces any pending latest-only update for the specified document so only the newest one remains active.
	/// </summary>
	/// <returns>
	/// A task that represents the latest update. A superseded update completes successfully
	/// without running its delegate; delegate faults and cancellation propagate to the caller.
	/// </returns>
	/// <exception cref="InvalidOperationException">
	/// The caller executes inside a queued scheduler operation and must queue the update after awaiting it instead.
	/// </exception>
	/// <remarks>
	/// The update is queued behind the operations already queued for the document, including a running update,
	/// and is skipped when it was superseded before it started. Queued delegates must not call back into the scheduler;
	/// that pattern is rejected with an <see cref="InvalidOperationException"/> instead of risking a deadlock.
	/// The <paramref name="reservation"/> is the call that makes the update, or <see langword="null"/> for an update
	/// with no place among the waiting calls; the update joins the lane unless a cancellation superseded
	/// the reservation after it was made.
	/// </remarks>
	internal Task EnqueueLatestUpdateAsync(
		DocumentUri documentUri,
		Func<CancellationToken, Task> operationAsync,
		CallOrderTracker.CallReservation? reservation = null
	)
	{
		_reentrancy.EnsureNotInside(nameof(EnqueueLatestUpdateAsync));

		var completionSource = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
		var node = new OperationLaneTracker.LaneNode();

		try
		{
			lock (_syncRoot)
			{
				// The answer and the join are one critical section: a cancellation either ran before it, and the update never joins, or runs
				// after it, and finds the registration.
				if (reservation is not null && _callOrder.IsSuperseded(reservation))
					return Task.CompletedTask;

				OperationLaneTracker.OperationLane lane = _lanes.GetOrCreate(documentUri);
				LatestUpdateTracker.UpdateHandle registration = _latestUpdates.Register(documentUri);

				node._completion = RunLatestUpdateNodeAsync(
					documentUri,
					lane,
					node,
					predecessor: lane.TailTask,
					registration,
					operationAsync,
					completionSource
				);

				_lanes.Append(lane, node);
			}
		}
		finally
		{
			node.Release();
		}

		return completionSource.Task;
	}

	/// <summary>
	/// Cancels the current latest-only update for the specified document, including one that is already running.
	/// </summary>
	/// <remarks>
	/// A pending update is skipped and completes without running its delegate. The running update is canceled
	/// even when a newer update superseded it, so an enqueue cannot hide it from this call. An update that reserved
	/// its place and still waits for the connection is skipped as well, because the cancellation supersedes
	/// its reservation before it cancels the registrations.
	/// </remarks>
	internal void CancelLatestUpdate(DocumentUri documentUri)
	{
		lock (_syncRoot)
			_callOrder.Supersede(documentUri);

		_latestUpdates.Cancel(documentUri);
	}

	/// <summary>
	/// Cancels every active latest-only update, whether queued, running, or waiting for the connection.
	/// </summary>
	internal void CancelAllLatestUpdates()
	{
		lock (_syncRoot)
			_callOrder.SupersedeAll();

		_latestUpdates.CancelAll();
	}

	/// <summary>
	/// Executes a latest-only update once its predecessor settled and it is still the latest update for its document.
	/// </summary>
	/// <remarks>
	/// The completion source's task completes, cancels, or faults with the update while the node task
	/// itself never faults.
	/// </remarks>
	private async Task RunLatestUpdateNodeAsync(
		DocumentUri documentUri,
		OperationLaneTracker.OperationLane lane,
		OperationLaneTracker.LaneNode node,
		Task predecessor,
		LatestUpdateTracker.UpdateHandle registration,
		Func<CancellationToken, Task> operationAsync,
		TaskCompletionSource<object?> completionSource
	)
	{
		try
		{
			await WaitForPredecessorsAsync(node._startGate.Task, [predecessor]).ConfigureAwait(false);

			CancellationTokenSource? source;

			lock (_syncRoot)
				source = _latestUpdates.Start(documentUri, registration);

			if (source is null)
			{
				completionSource.TrySetResult(null);
				return;
			}

			await _reentrancy
				.RunAsync(
					new OperationReentrancyGate.ActiveDocumentContext([documentUri]),

					async () =>
					{
						await operationAsync(source.Token).ConfigureAwait(false);
						return true;
					}
				)
				.ConfigureAwait(false);

			completionSource.TrySetResult(null);
		}
		catch (OperationCanceledException exception)
		{
			completionSource.TrySetCanceled(exception.CancellationToken);
		}
		catch (Exception exception)
		{
			// The node task doubles as the document lane tail; keep it fault-suppressed and surface the failure
			// through the caller's task instead so an ignored lane tail cannot fault unobserved.
			completionSource.TrySetException(exception);
		}
		finally
		{
			CompleteLatestUpdateNode(documentUri, lane, node, registration);
		}
	}

	/// <summary>
	/// Clears the update registrations and the lane tail once the settled node still owns them, removes the lane
	/// once it drained, and releases the registration's cancellation source.
	/// </summary>
	/// <param name="documentUri">The document associated with the update.</param>
	/// <param name="lane">The lane that owns the document.</param>
	/// <param name="node">The node that settled.</param>
	/// <param name="registration">The registration of the completed update.</param>
	private void CompleteLatestUpdateNode(
		DocumentUri documentUri,
		OperationLaneTracker.OperationLane lane,
		OperationLaneTracker.LaneNode node,
		LatestUpdateTracker.UpdateHandle registration
	)
	{
		lock (_syncRoot)
		{
			_latestUpdates.Complete(documentUri, registration);
			_lanes.Complete(lane, node);
		}

		registration.Dispose();
	}
}
