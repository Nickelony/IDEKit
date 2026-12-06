using System.Buffers;
using System.Globalization;
using System.Text;
using Nickelony.Lsp.Protocol;
using StreamJsonRpc;
using StreamJsonRpc.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Keeps the last messages of each direction of one session and the requests that wait for an answer,
/// and logs them when one waits too long.
/// </summary>
/// <remarks>
/// <para>
/// The formatter of the session records each message it decodes or encodes. A client request that waits past the
/// threshold for the server's answer makes the tracker log one entry with the waiting requests and the kept messages.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// Each request is reported once, and a later entry needs a server message since the last one, so a silent server gives
/// one entry.
/// </description>
/// </item>
/// <item>
/// <description>A server that still answers other requests does not hide a request that stalls later.</description>
/// </item>
/// <item>
/// <description>
/// The tracker keeps at most <see cref="MaxTrackedRequests"/> waiting requests per side and drops the oldest
/// beyond that.
/// </description>
/// </item>
/// <item>
/// <description>
/// A client-sent <c>workspace/diagnostic</c> request is never tracked, because a server may hold it open
/// until it has a report.
/// </description>
/// </item>
/// <item><description>The tracker never logs while it holds its lock.</description></item>
/// </list>
/// </remarks>
internal sealed class WireTrafficTracker : IDisposable
{
	private const int MaxListedRequests = 16;
	private const int MaxTrackedRequests = 1024;

	private readonly object _syncRoot = new();

	private readonly Queue<RecordedMessage> _received = [];
	private readonly Queue<RecordedMessage> _sent = [];

	private readonly Dictionary<RequestId, PendingRequest> _awaitingServer = [];
	private readonly Dictionary<RequestId, PendingRequest> _awaitingClient = [];

	private readonly int _maxRecentMessagesPerDirection;
	private readonly int _maxMessageCharacters;

	private readonly TimeSpan _requestWaitThreshold;
	private readonly long _connectionGeneration;
	private readonly TimeProvider _timeProvider;
	private readonly ILogger _logger;

	private ITimer? _timer;

	private bool _timerArmed;
	private bool _disposed;

	// The waiting requests that an earlier report listed, so a report names a request that was not reported yet.
	private readonly HashSet<RequestId> _reported = [];

	private bool _hasReported;

	// Whether the server sent a message since the last report, which tells a server that still answers from one that went silent.
	private bool _receivedSinceReport;

	/// <param name="options">The number of kept messages, the cut of one message and the wait threshold.</param>
	/// <param name="maxLoggedTextCharacters">
	/// The cut of server text in log lines, which also bounds a kept message, or <see langword="null"/> for none.
	/// </param>
	/// <param name="connectionGeneration">The connection generation that the report names.</param>
	/// <param name="timeProvider">The clock and the timer factory.</param>
	/// <param name="logger">The logger that receives the report.</param>
	internal WireTrafficTracker(
		HangReportOptions options,
		int? maxLoggedTextCharacters,
		long connectionGeneration,
		TimeProvider timeProvider,
		ILogger logger
	)
	{
		_maxRecentMessagesPerDirection = options.MaxRecentMessagesPerDirection;
		_maxMessageCharacters = Math.Min(options.MaxMessageCharacters, maxLoggedTextCharacters ?? int.MaxValue);
		_requestWaitThreshold = options.RequestWaitThreshold;
		_connectionGeneration = connectionGeneration;
		_timeProvider = timeProvider;
		_logger = logger;
	}

	/// <summary>The number of leading bytes of a message that the tracker renders, so a caller keeps no more.</summary>
	internal int MaxRecordedBytes => (int)Math.Min((long)_maxMessageCharacters * 4, int.MaxValue);

	/// <summary>Records a message the client wrote.</summary>
	/// <param name="message">The message.</param>
	/// <param name="head">
	/// The first bytes of the encoded form of the message, at least <see cref="MaxRecordedBytes"/>
	/// of them when it has that many.
	/// </param>
	/// <param name="totalBytes">The size of the whole encoded form of the message.</param>
	/// <param name="encoding">The encoding of <paramref name="head"/>.</param>
	internal void RecordSent(JsonRpcMessage message, ReadOnlySequence<byte> head, long totalBytes, Encoding encoding) =>
		Record(message, head, totalBytes, encoding, sent: true);

	/// <summary>Records a message the client read.</summary>
	/// <param name="message">The message.</param>
	/// <param name="encoded">The encoded form of the message.</param>
	/// <param name="encoding">The encoding of <paramref name="encoded"/>.</param>
	internal void RecordReceived(JsonRpcMessage message, ReadOnlySequence<byte> encoded, Encoding encoding) =>
		Record(message, head: encoded, totalBytes: encoded.Length, encoding, sent: false);

	/// <summary>Stops the timer; a tracker that is disposed logs nothing.</summary>
	public void Dispose()
	{
		ITimer? timer;

		lock (_syncRoot)
		{
			_disposed = true;
			timer = _timer;
			_timer = null;
		}

		timer?.Dispose();
	}

	private void Record(JsonRpcMessage message, ReadOnlySequence<byte> head, long totalBytes, Encoding encoding, bool sent)
	{
		string text = RenderCut(head, totalBytes, encoding);
		long timestamp = _timeProvider.GetTimestamp();

		string? method = (message as JsonRpcRequest)?.Method;
		RequestId id = (message as IJsonRpcMessageWithId)?.RequestId ?? default;

		lock (_syncRoot)
		{
			if (_disposed)
				return;

			Queue<RecordedMessage> recent = sent ? _sent : _received;
			recent.Enqueue(new RecordedMessage(timestamp, text));

			while (recent.Count > _maxRecentMessagesPerDirection)
				recent.Dequeue();

			if (!sent)
				NoteMessageReceived();

			if (id.IsEmpty)
				return;

			if (method is not null)
			{
				// The server may hold this request open until it has something to report, so waiting is its normal state and not a hang.
				if (sent && method == LspMethodNames.WorkspaceDiagnostic)
					return;

				AddPending(sent ? _awaitingServer : _awaitingClient, id, new PendingRequest(method, timestamp));

				if (sent)
					ArmTimer(_requestWaitThreshold);
			}
			else
			{
				Dictionary<RequestId, PendingRequest> answered = sent ? _awaitingClient : _awaitingServer;

				if (answered.Remove(id) && !sent)
					_ = _reported.Remove(id);
			}
		}
	}

	// The caller holds the lock. A request that never gets an answer stays pending, so the oldest go once the map is full.
	private void AddPending(Dictionary<RequestId, PendingRequest> pending, RequestId id, PendingRequest request)
	{
		pending[id] = request;

		if (pending.Count <= MaxTrackedRequests)
			return;

		RequestId oldestId = pending.MinBy(static pair => pair.Value.Timestamp).Key;

		_ = pending.Remove(oldestId);

		if (ReferenceEquals(pending, _awaitingServer))
			_ = _reported.Remove(oldestId);
	}

	// The caller holds the lock. The first message after a report may come from a server that answers again, so the check for a request that
	// stalled meanwhile runs now.
	private void NoteMessageReceived()
	{
		bool wasSilent = !_receivedSinceReport;
		_receivedSinceReport = true;

		if (wasSilent && _hasReported && TryGetOldestUnreported(out _, out _))
			ArmTimer(TimeSpan.Zero);
	}

	// The caller holds the lock.
	private bool TryGetOldestUnreported(out RequestId id, out PendingRequest request)
	{
		bool found = false;

		id = default;
		request = default;

		foreach ((RequestId candidateId, PendingRequest candidate) in _awaitingServer)
		{
			if (_reported.Contains(candidateId) || (found && candidate.Timestamp >= request.Timestamp))
				continue;

			id = candidateId;
			request = candidate;
			found = true;
		}

		return found;
	}

	// Only the head of the message is decoded, so a large answer costs no more than a small one.
	private string RenderCut(ReadOnlySequence<byte> head, long length, Encoding encoding)
	{
		long headBytes = Math.Min(head.Length, (long)_maxMessageCharacters * 4);

		string text = encoding.GetString(head.Slice(0, headBytes));

		if (length == headBytes && text.Length <= _maxMessageCharacters)
			return text;

		int kept = Math.Min(text.Length, _maxMessageCharacters);

		if (kept > 0 && char.IsHighSurrogate(text[kept - 1]))
			kept--;

		return string.Create(CultureInfo.InvariantCulture, $"{text.AsSpan(0, kept)} [cut: {length} bytes]");
	}

	// The caller holds the lock.
	private void ArmTimer(TimeSpan dueTime)
	{
		if (_timerArmed)
			return;

		_timerArmed = true;

		if (_timer is null)
			_timer = _timeProvider.CreateTimer(callback: _ => CheckWaitingRequests(), state: null, dueTime, period: Timeout.InfiniteTimeSpan);
		else
			_ = _timer.Change(dueTime, Timeout.InfiniteTimeSpan);
	}

	private void CheckWaitingRequests()
	{
		string? report = null;

		lock (_syncRoot)
		{
			_timerArmed = false;

			if (_disposed || !TryGetOldestUnreported(out RequestId oldestId, out PendingRequest oldest))
				return;

			TimeSpan waited = _timeProvider.GetElapsedTime(oldest.Timestamp);

			if (waited < _requestWaitThreshold)
			{
				ArmTimer(_requestWaitThreshold - waited);
				return;
			}

			// A server that sent nothing since the last report went silent, and the entry already says so; the next message it sends runs the check again.
			if (_hasReported && !_receivedSinceReport)
				return;

			report = BuildReport(
				oldestId,
				oldest,
				waited,
				cause: string.Create(
					CultureInfo.InvariantCulture,
					$"that is past the threshold of {(long)_requestWaitThreshold.TotalMilliseconds} ms"
				)
			);

			MarkWaitingRequestsReported(minWait: _requestWaitThreshold);

			// A request that waits for less than the threshold is reported when it reaches it.
			if (TryGetOldestUnreported(out _, out PendingRequest next))
				ArmTimer(_requestWaitThreshold - _timeProvider.GetElapsedTime(next.Timestamp));
		}

		_logger.LogWarning("{HangReport}", report);
	}

	/// <summary>
	/// Logs the report for the request that has waited longest now, whatever it has waited, because the session
	/// cannot wait on its answer.
	/// </summary>
	/// <param name="reason">
	/// Why the session cannot wait on, as a clause such as <c>the session was marked unresponsive</c>,
	/// which the report states.
	/// </param>
	/// <remarks>
	/// Nothing is logged when no request waits, when every waiting request was reported already, or after disposal.
	/// </remarks>
	internal void ReportWaitingRequests(string reason)
	{
		string report;

		lock (_syncRoot)
		{
			if (_disposed || !TryGetOldestUnreported(out RequestId oldestId, out PendingRequest oldest))
				return;

			report = BuildReport(oldestId, oldest, waited: _timeProvider.GetElapsedTime(oldest.Timestamp), cause: reason);
			MarkWaitingRequestsReported(minWait: TimeSpan.Zero);
		}

		_logger.LogWarning("{HangReport}", report);
	}

	// The caller holds the lock. The entry lists the waiting requests, so the ones that waited at least the minimum count as reported.
	private void MarkWaitingRequestsReported(TimeSpan minWait)
	{
		foreach ((RequestId id, PendingRequest request) in _awaitingServer)
		{
			if (_timeProvider.GetElapsedTime(request.Timestamp) >= minWait)
				_ = _reported.Add(id);
		}

		_hasReported = true;
		_receivedSinceReport = false;
	}

	// The caller holds the lock.
	private string BuildReport(RequestId oldestId, PendingRequest oldest, TimeSpan waited, string cause)
	{
		var builder = new StringBuilder();

		builder.Append(
			CultureInfo.InvariantCulture,
			$"Language server connection generation {_connectionGeneration}: the request '{oldest.Method}' (id {oldestId}) has waited {(long)waited.TotalMilliseconds} ms for an answer, and {cause}."
		);

		AppendPending(builder, "Requests that wait for the server's answer, oldest first:", _awaitingServer);
		AppendPending(builder, "Requests of the server that wait for the client's answer, oldest first:", _awaitingClient);

		AppendRecent(builder, "Last messages sent, oldest first:", _sent);
		AppendRecent(builder, "Last messages received, oldest first:", _received);

		return builder.ToString();
	}

	private void AppendPending(StringBuilder builder, string heading, Dictionary<RequestId, PendingRequest> pending)
	{
		builder.AppendLine().Append(heading);

		if (pending.Count == 0)
		{
			builder.AppendLine().Append("  (none)");
			return;
		}

		foreach ((RequestId id, PendingRequest request) in pending.OrderBy(static pair => pair.Value.Timestamp).Take(MaxListedRequests))
		{
			builder
				.AppendLine()
				.Append(
					CultureInfo.InvariantCulture,
					$"  - {request.Method}, id {id}, {(long)_timeProvider.GetElapsedTime(request.Timestamp).TotalMilliseconds} ms"
				);
		}

		if (pending.Count > MaxListedRequests)
			builder.AppendLine().Append(CultureInfo.InvariantCulture, $"  ... and {pending.Count - MaxListedRequests} more");
	}

	private void AppendRecent(StringBuilder builder, string heading, Queue<RecordedMessage> recent)
	{
		builder.AppendLine().Append(heading);

		if (recent.Count == 0)
		{
			builder.AppendLine().Append("  (none)");
			return;
		}

		foreach (RecordedMessage message in recent)
		{
			builder
				.AppendLine()
				.Append(
					CultureInfo.InvariantCulture,
					$"  - {(long)_timeProvider.GetElapsedTime(message.Timestamp).TotalMilliseconds} ms ago: {message.Text}"
				);
		}
	}

	private readonly record struct RecordedMessage(long Timestamp, string Text);

	private readonly record struct PendingRequest(string Method, long Timestamp);
}
