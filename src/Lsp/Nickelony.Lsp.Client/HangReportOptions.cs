namespace Nickelony.Lsp.Client;

/// <summary>Describes the report that the client logs when a request waits too long for the server's answer.</summary>
/// <remarks>
/// <para>
/// The client keeps the last messages of each direction of a session, and when a request
/// has waited for <see cref="RequestWaitBound"/> it logs them at warning level in one entry with the requests
/// that wait for an answer. The client logs the same entry when it ends a session while a request still waits,
/// whatever the request has waited: when the session is marked unresponsive and when its teardown starts.
/// A request is reported once. After the first entry, a session reports a request that waited
/// past the bound only when the server sent a message since, so a server that stopped answering produces one entry
/// and not one per request. A <c>workspace/diagnostic</c> request is never reported, because a server may hold it open
/// until it has a report.
/// </para>
/// <para>
/// The kept messages are text from the server and the host, such as the content of a document
/// that a notification carries, so a host that must not log such text sets <see cref="RecentMessagesPerDirection"/>
/// to zero.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var options = LanguageServerClientOptions.Default with
/// {
///     HangReport = HangReportOptions.Default with { RequestWaitBound = TimeSpan.FromSeconds(10) }
/// };
/// </code>
/// </example>
public sealed record HangReportOptions
{
	private int _recentMessagesPerDirection = 16;
	private int _maxMessageCharacters = 2048;

	private TimeSpan _requestWaitBound = TimeSpan.FromSeconds(30.0);

	/// <summary>The options with every member at its default.</summary>
	public static HangReportOptions Default { get; } = new();

	/// <summary>
	/// The number of messages kept for each direction; defaults to 16, and zero turns the report off.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	public int RecentMessagesPerDirection
	{
		get => _recentMessagesPerDirection;
		init =>
			_recentMessagesPerDirection =
				value >= 0
					? value
					: throw new ArgumentOutOfRangeException(nameof(RecentMessagesPerDirection), value, "The count must not be negative.");
	}

	/// <summary>The most characters the report keeps of one message; defaults to 2,048.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// The report cuts a message at the smaller
	/// of this value and <see cref="LanguageServerOutputOptions.MaxLoggedTextCharacters"/>, and states the size
	/// of the whole message in bytes.
	/// </remarks>
	public int MaxMessageCharacters
	{
		get => _maxMessageCharacters;
		init =>
			_maxMessageCharacters =
				value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(MaxMessageCharacters), value, "The count must be positive.");
	}

	/// <summary>
	/// The time a request waits for its answer before the client logs the report; defaults to 30 seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is zero, negative, infinite, or longer than the timer-based cancellation limit.
	/// </exception>
	public TimeSpan RequestWaitBound
	{
		get => _requestWaitBound;
		init => _requestWaitBound = LanguageServerClientOptions.ValidateTimeout(value, nameof(RequestWaitBound));
	}
}
