using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// A view whose calls complete on a later turn: a member that <see cref="GateOn"/> names starts, records the start, and finishes only when the test
/// calls <see cref="Resume"/> or <see cref="Fault"/>, so a test holds the coordinator inside a call and races another operation into that window.
/// </summary>
/// <remarks>
/// The state of the view changes when a call finishes, as the state of an editor that applies
/// a snapshot asynchronously does. Like <see cref="DocumentTextViewBase"/>, it ignores a snapshot older than the one it holds, keeps typed text
/// a refresh meets, and refuses typing while a delete lease holds it.
/// </remarks>
internal sealed class GatedDocumentView(string viewId = "yielding") : IDocumentPublishingView, IDocumentDeleteLeaseView
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	private readonly object _lock = new();
	private readonly HashSet<string> _yielding = new(StringComparer.Ordinal);
	private readonly Dictionary<string, List<TaskCompletionSource>> _waiting = new(StringComparer.Ordinal);
	private readonly Dictionary<string, int> _starts = new(StringComparer.Ordinal);
	private readonly List<(string Member, int Count, TaskCompletionSource Signal)> _startWaiters = [];
	private readonly Queue<DocumentViewOpenResult> _openResults = new();
	private readonly List<string> _calls = [];
	private readonly List<(string What, int ThreadId)> _touches = [];

	private EventHandler<ApplyRequestedEventArgs>? _applyRequested;
	private DocumentSnapshot? _held;

	private int _leaseDepth;
	private int _closeCount;
	private int _releaseCount;

	private bool _rejectsLease;

	public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested
	{
		add
		{
			lock (_lock)
				_applyRequested += value;
		}
		remove
		{
			lock (_lock)
				_applyRequested -= value;
		}
	}

	public string ViewId
	{
		get
		{
			Touch(nameof(ViewId));
			return viewId;
		}
	}

	public DocumentKey? DocumentKey
	{
		get
		{
			Touch(nameof(DocumentKey));

			lock (_lock)
				return _held?.DocumentKey;
		}
	}

	public bool HasPendingEdits
	{
		get
		{
			Touch(nameof(HasPendingEdits));
			return HoldsPendingEdits();
		}
	}

	public bool HasConflict
	{
		get
		{
			Touch(nameof(HasConflict));
			return false;
		}
	}

	/// <summary>The text the view shows.</summary>
	public string Text { get; private set; } = string.Empty;

	/// <summary>The number of delete leases the view holds.</summary>
	public int LeaseDepth => Volatile.Read(ref _leaseDepth);

	public int CloseCount => Volatile.Read(ref _closeCount);

	public int ReleaseCount => Volatile.Read(ref _releaseCount);

	public int SubscriberCount
	{
		get
		{
			lock (_lock)
				return _applyRequested?.GetInvocationList().Length ?? 0;
		}
	}

	/// <summary>The snapshot the view holds, or <see langword="null"/> while it shows no document.</summary>
	public DocumentSnapshot? Held
	{
		get
		{
			lock (_lock)
				return _held;
		}
	}

	/// <summary>The calls the view started and finished, as <c>Member:start</c> and <c>Member:end</c>, in order.</summary>
	public string[] Calls
	{
		get
		{
			lock (_lock)
				return [.. _calls];
		}
	}

	/// <summary>The members the coordinator read or started, with the managed thread that did it, in order.</summary>
	public (string What, int ThreadId)[] Touches
	{
		get
		{
			lock (_lock)
				return [.. _touches];
		}
	}

	/// <summary>Makes the named members wait for <see cref="Resume"/> or <see cref="Fault"/> before they finish.</summary>
	public GatedDocumentView GateOn(params string[] members)
	{
		lock (_lock)
		{
			foreach (string member in members)
				_yielding.Add(member);
		}

		return this;
	}

	/// <summary>Makes the next <see cref="OpenAsync"/> that finishes answer with <paramref name="result"/>.</summary>
	public GatedDocumentView AnswerOpenWith(DocumentViewOpenResult result)
	{
		lock (_lock)
			_openResults.Enqueue(result);

		return this;
	}

	/// <summary>Makes <see cref="EnterDeleteLeaseAsync"/> answer that the view cannot enter the lease.</summary>
	public GatedDocumentView RejectLease()
	{
		_rejectsLease = true;
		return this;
	}

	/// <summary>Completes when the view started <paramref name="count"/> calls of <paramref name="member"/>.</summary>
	public Task StartedAsync(string member, int count = 1)
	{
		lock (_lock)
		{
			if (_starts.GetValueOrDefault(member) >= count)
				return Task.CompletedTask;

			var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			_startWaiters.Add((member, count, signal));

			return signal.Task.WaitAsync(s_timeout);
		}
	}

	/// <summary>Finishes the oldest waiting call of <paramref name="member"/>, or the newest one when <paramref name="newest"/> is set.</summary>
	public void Resume(string member, bool newest = false) => TakeWaiting(member, newest).SetResult();

	/// <summary>Finishes the oldest waiting call of <paramref name="member"/> with <paramref name="exception"/>.</summary>
	public void Fault(string member, Exception exception) => TakeWaiting(member, newest: false).SetException(exception);

	/// <summary>Types text; the editor refuses it, and returns <see langword="false"/>, while a delete lease holds the view.</summary>
	public bool Type(string text)
	{
		if (LeaseDepth > 0)
			return false;

		Text = text;
		return true;
	}

	public async ValueTask<DocumentViewOpenResult> OpenAsync(DocumentSnapshot snapshot)
	{
		await PauseAsync(nameof(OpenAsync)).ConfigureAwait(false);

		DocumentViewOpenResult result;

		lock (_lock)
			result = _openResults.Count > 0 ? _openResults.Dequeue() : new DocumentViewOpenResult(DocumentViewOpenOutcome.Opened);

		if (result.Outcome == DocumentViewOpenOutcome.Opened)
			Adopt(snapshot);

		End(nameof(OpenAsync));
		return result;
	}

	public async ValueTask<DocumentViewRefreshResult> RefreshAsync(DocumentSnapshot snapshot)
	{
		await PauseAsync(nameof(RefreshAsync)).ConfigureAwait(false);

		DocumentViewRefreshOutcome outcome = DocumentViewRefreshOutcome.Refreshed;

		if (!IsOlder(snapshot))
		{
			if (HoldsPendingEdits())
				outcome = DocumentViewRefreshOutcome.MarkedStale;
			else
				Adopt(snapshot);
		}

		End(nameof(RefreshAsync));
		return new DocumentViewRefreshResult(outcome);
	}

	public async ValueTask<DocumentViewIdentityResult> AcknowledgeIdentityAsync(DocumentViewIdentityChange change)
	{
		await PauseAsync(nameof(AcknowledgeIdentityAsync)).ConfigureAwait(false);

		if (!IsOlder(change.Snapshot))
			Adopt(change.Snapshot);

		End(nameof(AcknowledgeIdentityAsync));
		return new DocumentViewIdentityResult(DocumentViewIdentityOutcome.Updated);
	}

	public async ValueTask<DocumentViewApplyResult> AcknowledgeApplyAsync(DocumentMutationResult result)
	{
		await PauseAsync(nameof(AcknowledgeApplyAsync)).ConfigureAwait(false);

		if (result.Snapshot is { } snapshot && !IsOlder(snapshot))
			Adopt(snapshot);

		End(nameof(AcknowledgeApplyAsync));
		return new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied);
	}

	public async ValueTask CloseAsync()
	{
		await PauseAsync(nameof(CloseAsync)).ConfigureAwait(false);

		lock (_lock)
			_held = null;

		Interlocked.Increment(ref _closeCount);
		End(nameof(CloseAsync));
	}

	public async ValueTask<DocumentViewDeleteLeaseResult> EnterDeleteLeaseAsync()
	{
		await PauseAsync(nameof(EnterDeleteLeaseAsync)).ConfigureAwait(false);

		DocumentViewDeleteLeaseResult result = _rejectsLease
			? new DocumentViewDeleteLeaseResult(DocumentViewDeleteLeaseOutcome.Failed)
			: new DocumentViewDeleteLeaseResult(DocumentViewDeleteLeaseOutcome.Entered);

		if (!_rejectsLease)
			Interlocked.Increment(ref _leaseDepth);

		End(nameof(EnterDeleteLeaseAsync));
		return result;
	}

	public async ValueTask<DocumentViewDeleteLeaseResult> ReleaseDeleteLeaseAsync()
	{
		await PauseAsync(nameof(ReleaseDeleteLeaseAsync)).ConfigureAwait(false);

		Interlocked.Increment(ref _releaseCount);

		if (LeaseDepth > 0)
			Interlocked.Decrement(ref _leaseDepth);

		End(nameof(ReleaseDeleteLeaseAsync));
		return new DocumentViewDeleteLeaseResult(DocumentViewDeleteLeaseOutcome.Released);
	}

	public async ValueTask PublishPendingEditsAsync(CancellationToken cancellationToken = default)
	{
		await PauseAsync(nameof(PublishPendingEditsAsync)).ConfigureAwait(false);

		EventHandler<ApplyRequestedEventArgs>? handler;
		DocumentSnapshot? held;

		lock (_lock)
		{
			handler = _applyRequested;
			held = _held;
		}

		if (HoldsPendingEdits() && held is not null)
			handler?.Invoke(this, new ApplyRequestedEventArgs(new DocumentReplaceRequest(held.Identity, Text, held.FileFormat)));

		End(nameof(PublishPendingEditsAsync));
	}

	private ValueTask PauseAsync(string member)
	{
		TaskCompletionSource? gate = null;

		lock (_lock)
		{
			_calls.Add($"{member}:start");
			_touches.Add((member, Environment.CurrentManagedThreadId));

			_starts[member] = _starts.GetValueOrDefault(member) + 1;

			foreach ((string waitingMember, int count, TaskCompletionSource signal) in _startWaiters.ToArray())
			{
				if (waitingMember == member && _starts[member] >= count)
				{
					signal.TrySetResult();
					_startWaiters.Remove((waitingMember, count, signal));
				}
			}

			if (_yielding.Contains(member))
			{
				gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

				if (!_waiting.TryGetValue(member, out List<TaskCompletionSource>? queue))
					_waiting[member] = queue = [];

				queue.Add(gate);
			}
		}

		return gate is null ? ValueTask.CompletedTask : new ValueTask(gate.Task);
	}

	private TaskCompletionSource TakeWaiting(string member, bool newest)
	{
		lock (_lock)
		{
			if (_waiting.TryGetValue(member, out List<TaskCompletionSource>? queue) && queue.Count > 0)
			{
				int index = newest ? queue.Count - 1 : 0;
				TaskCompletionSource gate = queue[index];

				queue.RemoveAt(index);
				return gate;
			}
		}

		throw new InvalidOperationException($"No call of {member} waits.");
	}

	private void End(string member)
	{
		lock (_lock)
			_calls.Add($"{member}:end");
	}

	private bool HoldsPendingEdits()
	{
		lock (_lock)
			return _held is not null && !string.Equals(Text, _held.Content, StringComparison.Ordinal);
	}

	private void Touch(string what)
	{
		lock (_lock)
			_touches.Add((what, Environment.CurrentManagedThreadId));
	}

	private bool IsOlder(DocumentSnapshot snapshot)
	{
		lock (_lock)
			return _held is { } held && held.DocumentKey == snapshot.DocumentKey && snapshot.Version < held.Version;
	}

	private void Adopt(DocumentSnapshot snapshot)
	{
		lock (_lock)
		{
			_held = snapshot;
			Text = snapshot.Content;
		}
	}
}
