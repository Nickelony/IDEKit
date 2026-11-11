using System.Buffers;
using System.Globalization;
using System.Text;
using StreamJsonRpc;
using StreamJsonRpc.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Keeps the last messages of each direction of one session and the requests that wait for an answer, and logs them when one waits too long.
/// </summary>
/// <remarks>
/// <para>
/// The formatter of the session records every message it decodes or encodes. A request that waits for the server's answer for the configured
/// bound makes the tracker log one entry with the waiting requests and the kept messages. A later report needs a different oldest waiting request,
/// so a server that never answers produces one entry and not one per request.
/// </para>
/// <para>
/// The tracker takes its own lock for each call and never calls into the logger while it holds it.
/// </para>
/// </remarks>
internal sealed class WireTrafficTracker : IDisposable
{
	private const int MaxListedRequests = 16;

	private readonly object _syncRoot = new();

	private readonly Queue<RecordedMessage> _received = [];
	private readonly Queue<RecordedMessage> _sent = [];

	private readonly Dictionary<RequestId, PendingRequest> _awaitingServer = [];
	private readonly Dictionary<RequestId, PendingRequest> _awaitingClient = [];

	private readonly int _capacity;
	private readonly int _maxMessageCharacters;

	private readonly TimeSpan _requestWaitBound;
	private readonly long _connectionGeneration;
	private readonly TimeProvider _timeProvider;
	private readonly ILogger _logger;

	private ITimer? _timer;

	private bool _timerArmed;
	private bool _disposed;

	private RequestId? _lastReportedOldest;

	/// <param name="options">The number of kept messages, the cut of one message and the wait bound.</param>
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
		_capacity = options.RecentMessagesPerDirection;
		_maxMessageCharacters = Math.Min(options.MaxMessageCharacters, maxLoggedTextCharacters ?? int.MaxValue);
		_requestWaitBound = options.RequestWaitBound;
		_connectionGeneration = connectionGeneration;
		_timeProvider = timeProvider;
		_logger = logger;
	}

	/// <summary>Records a message the client wrote.</summary>
	/// <param name="message">The message.</param>
	/// <param name="encoded">The encoded form of the message.</param>
	/// <param name="encoding">The encoding of <paramref name="encoded"/>.</param>
	internal void RecordSent(JsonRpcMessage message, ReadOnlySequence<byte> encoded, Encoding encoding) =>
		Record(message, encoded, encoding, sent: true);

	/// <summary>Records a message the client read.</summary>
	/// <param name="message">The message.</param>
	/// <param name="encoded">The encoded form of the message.</param>
	/// <param name="encoding">The encoding of <paramref name="encoded"/>.</param>
	internal void RecordReceived(JsonRpcMessage message, ReadOnlySequence<byte> encoded, Encoding encoding) =>
		Record(message, encoded, encoding, sent: false);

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

	private void Record(JsonRpcMessage message, ReadOnlySequence<byte> encoded, Encoding encoding, bool sent)
	{
		string text = RenderCut(encoded, encoding);
		long timestamp = _timeProvider.GetTimestamp();

		string? method = (message as JsonRpcRequest)?.Method;
		RequestId id = (message as IJsonRpcMessageWithId)?.RequestId ?? default;

		lock (_syncRoot)
		{
			if (_disposed)
				return;

			Queue<RecordedMessage> recent = sent ? _sent : _received;
			recent.Enqueue(new RecordedMessage(timestamp, text));

			while (recent.Count > _capacity)
				recent.Dequeue();

			if (id.IsEmpty)
				return;

			if (method is not null)
			{
				(sent ? _awaitingServer : _awaitingClient)[id] = new PendingRequest(method, timestamp);

				if (sent)
					ArmTimer(_requestWaitBound);
			}
			else
			{
				_ = (sent ? _awaitingClient : _awaitingServer).Remove(id);
			}
		}
	}

	// Only the head of the message is decoded, so a large answer costs no more than a small one.
	private string RenderCut(ReadOnlySequence<byte> encoded, Encoding encoding)
	{
		long length = encoded.Length;
		long headBytes = Math.Min(length, (long)_maxMessageCharacters * 4);

		string text = encoding.GetString(encoded.Slice(0, headBytes));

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

			if (_disposed || _awaitingServer.Count == 0)
				return;

			(RequestId oldestId, PendingRequest oldest) = _awaitingServer.MinBy(static pair => pair.Value.Timestamp);
			TimeSpan waited = _timeProvider.GetElapsedTime(oldest.Timestamp);

			if (waited < _requestWaitBound)
			{
				ArmTimer(_requestWaitBound - waited);
				return;
			}

			// The tracker waits for the next request before it checks again, so the wait of a stalled request is reported once.
			if (_lastReportedOldest is { } reported && reported.Equals(oldestId))
				return;

			_lastReportedOldest = oldestId;

			report = BuildReport(
				oldestId,
				oldest,
				waited,
				cause: string.Create(CultureInfo.InvariantCulture, $"that is past the bound of {(long)_requestWaitBound.TotalMilliseconds} ms")
			);
		}

		_logger.LogWarning("{HangReport}", report);
	}

	/// <summary>
	/// Logs the report for the request that has waited longest now, whatever it has waited, because the session cannot wait on its answer.
	/// </summary>
	/// <param name="reason">
	/// Why the session cannot wait on, as a clause such as <c>the session was marked unresponsive</c>, which the report states.
	/// </param>
	/// <remarks>
	/// Nothing is logged when no request waits, when the request that has waited longest was reported already, or after disposal.
	/// </remarks>
	internal void ReportWaitingRequests(string reason)
	{
		string report;

		lock (_syncRoot)
		{
			if (_disposed || _awaitingServer.Count == 0)
				return;

			(RequestId oldestId, PendingRequest oldest) = _awaitingServer.MinBy(static pair => pair.Value.Timestamp);

			if (_lastReportedOldest is { } reported && reported.Equals(oldestId))
				return;

			_lastReportedOldest = oldestId;
			report = BuildReport(oldestId, oldest, waited: _timeProvider.GetElapsedTime(oldest.Timestamp), cause: reason);
		}

		_logger.LogWarning("{HangReport}", report);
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
				.Append(CultureInfo.InvariantCulture, $"  - {request.Method}, id {id}, {(long)_timeProvider.GetElapsedTime(request.Timestamp).TotalMilliseconds} ms");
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
				.Append(CultureInfo.InvariantCulture, $"  - {(long)_timeProvider.GetElapsedTime(message.Timestamp).TotalMilliseconds} ms ago: {message.Text}");
		}
	}

	private readonly record struct RecordedMessage(long Timestamp, string Text);

	private readonly record struct PendingRequest(string Method, long Timestamp);
}
