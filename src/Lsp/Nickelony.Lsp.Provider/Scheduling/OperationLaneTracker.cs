using System.Diagnostics;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Holds the serialized operation lane of each document and the one lane that every exclusive operation joins.
/// </summary>
/// <remarks>
/// <para>
/// A document lane exists while it holds a queued or running node: the first node to join creates it and the last node
/// to settle removes it, so an idle scheduler holds no lane. A node waits for the tail its lanes held when it joined
/// and then becomes their new tail.
/// </para>
/// <para>
/// The members that change a lane or the table require the caller to hold
/// the scheduler's lock, except <see cref="Release"/>, which takes it itself.
/// </para>
/// </remarks>
internal sealed class OperationLaneTracker(object syncRoot, DocumentIdentityPolicy identityPolicy)
{
	private readonly Dictionary<DocumentUri, OperationLane> _documentLanes = new(identityPolicy.Comparer);
	private readonly OperationLane _exclusiveLane = new(documentUri: null);

	/// <summary>The number of document lanes that hold a queued or running node.</summary>
	/// <remarks>
	/// A test reads it to see that a drained lane is removed; production code never branches on it.
	/// </remarks>
	internal int DocumentLaneCount
	{
		get
		{
			lock (syncRoot)
				return _documentLanes.Count;
		}
	}

	/// <summary>
	/// Captures the lanes one operation node joins, creating the document lanes that do not exist yet.
	/// </summary>
	/// <param name="documentUris">The distinct documents whose lanes the node joins.</param>
	/// <param name="joinsExclusiveLane">
	/// Whether the node also joins the lane that every exclusive operation shares.
	/// </param>
	/// <returns>The lanes the node joins, with the exclusive lane first when it is joined.</returns>
	internal OperationLane[] Capture(DocumentUri[] documentUris, bool joinsExclusiveLane)
	{
		AssertLockHeld();

		var lanes = new OperationLane[(joinsExclusiveLane ? 1 : 0) + documentUris.Length];
		int index = 0;

		if (joinsExclusiveLane)
			lanes[index++] = _exclusiveLane;

		for (int i = 0; i < documentUris.Length; i++)
			lanes[index++] = GetOrCreate(documentUris[i]);

		return lanes;
	}

	/// <summary>Returns the operation lane for the supplied document, creating it on first use.</summary>
	/// <param name="documentUri">The document.</param>
	/// <returns>The lane that owns the document.</returns>
	internal OperationLane GetOrCreate(DocumentUri documentUri)
	{
		AssertLockHeld();

		if (!_documentLanes.TryGetValue(documentUri, out OperationLane? lane))
		{
			lane = new OperationLane(documentUri);
			_documentLanes[documentUri] = lane;
		}

		return lane;
	}

	/// <summary>Makes a node the tail of every lane it joins, so later work on those lanes waits for it.</summary>
	/// <param name="lanes">The lanes the node joined, as <see cref="Capture"/> returned them.</param>
	/// <param name="node">The node that becomes their tail.</param>
	internal void Append(OperationLane[] lanes, LaneNode node)
	{
		AssertLockHeld();

		for (int i = 0; i < lanes.Length; i++)
			lanes[i]._tail = node;
	}

	/// <summary>Makes a node the tail of the lane it joins, so later work on that lane waits for it.</summary>
	/// <param name="lane">The lane the node joined, as <see cref="GetOrCreate"/> returned it.</param>
	/// <param name="node">The node that becomes its tail.</param>
	internal void Append(OperationLane lane, LaneNode node)
	{
		AssertLockHeld();
		lane._tail = node;
	}

	/// <summary>
	/// Clears the tail of a lane when the settled node still owns it, and removes the lane once it drained.
	/// </summary>
	/// <param name="lane">The lane the node was queued on.</param>
	/// <param name="node">The node that settled.</param>
	internal void Complete(OperationLane lane, LaneNode node)
	{
		AssertLockHeld();

		if (ReferenceEquals(lane._tail, node))
			lane._tail = null;

		Prune(lane);
	}

	/// <summary>
	/// Clears the tails of the lanes a settled operation node was queued on and removes the lanes that drained.
	/// </summary>
	/// <param name="lanes">The lanes the node joined.</param>
	/// <param name="node">The node that settled.</param>
	internal void Release(OperationLane[] lanes, LaneNode node)
	{
		lock (syncRoot)
		{
			for (int i = 0; i < lanes.Length; i++)
				Complete(lanes[i], node);
		}
	}

	/// <summary>
	/// Removes a document lane once it has fully drained and is still the registered lane of its document.
	/// </summary>
	/// <param name="lane">The lane to remove once it is idle.</param>
	private void Prune(OperationLane lane)
	{
		if (
			lane.IsIdle
			&& lane._documentUri is { } documentUri
			&& _documentLanes.TryGetValue(documentUri, out OperationLane? currentLane)
			&& ReferenceEquals(currentLane, lane)
		)
		{
			_documentLanes.Remove(documentUri);
		}
	}

	[Conditional("DEBUG")]
	private void AssertLockHeld() => Debug.Assert(Monitor.IsEntered(syncRoot), "The scheduler lock must be held.");

	/// <summary>
	/// One queued node of an operation lane: the start gate the enqueuing call releases and the task its successors
	/// await as their predecessor.
	/// </summary>
	internal sealed class LaneNode
	{
		/// <summary>
		/// The gate that keeps the delegate from running while the enqueuing call still holds the scheduler lock.
		/// </summary>
		internal readonly TaskCompletionSource<bool> _startGate = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>The task that completes when the node settled.</summary>
		internal Task _completion = Task.CompletedTask;

		/// <summary>Releases the start gate so the queued delegate may run.</summary>
		internal void Release() => _startGate.TrySetResult(true);
	}

	/// <summary>Tracks the serialized operation lane of one key.</summary>
	/// <param name="documentUri">
	/// The document this lane serializes, or <see langword="null"/> for the exclusive lane.
	/// </param>
	internal sealed class OperationLane(DocumentUri? documentUri)
	{
		/// <summary>The document this lane serializes, or <see langword="null"/> for the exclusive lane.</summary>
		internal readonly DocumentUri? _documentUri = documentUri;

		/// <summary>The tail node of the serialized lane, or <see langword="null"/> when the lane is idle.</summary>
		internal LaneNode? _tail;

		/// <summary>The task a node queued on this lane awaits as its predecessor.</summary>
		internal Task TailTask => _tail?._completion ?? Task.CompletedTask;

		/// <summary>Whether the lane holds no queued or running node.</summary>
		internal bool IsIdle => _tail is null;
	}
}
