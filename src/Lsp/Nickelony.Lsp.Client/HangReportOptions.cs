namespace Nickelony.Lsp.Client;

/// <summary>Describes the report that the client logs when a request waits too long for the server's answer.</summary>
/// <remarks>
/// <para>
/// The client keeps the last messages of each direction of a session. When a request
/// has waited for <see cref="RequestWaitThreshold"/>, it logs them at warning level in one entry with the waiting
/// requests.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The same entry is logged when a session ends with a request still waiting, whatever that request has waited:
/// when the session is marked unresponsive or its teardown starts.
/// </description>
/// </item>
/// <item>
/// <description>
/// A request is reported once. After the first entry, a request that waited past the threshold
/// is reported only when the server sent a message since, so a server that stopped answering produces one entry
/// and not one per request.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <c>workspace/diagnostic</c> request is never reported, because a server may hold it open until it has a report.
/// </description>
/// </item>
/// </list>
/// <para>
/// The kept messages can hold document content, so a host that must not log such text sets
/// <see cref="MaxRecentMessagesPerDirection"/> to zero.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var options = LanguageServerClientOptions.Default with
/// {
///     HangReport = HangReportOptions.Default with { RequestWaitThreshold = TimeSpan.FromSeconds(10) }
/// };
/// </code>
/// </example>
public sealed record HangReportOptions
{
	private int _maxRecentMessagesPerDirection = 16;
	private int _maxMessageCharacters = 2048;

	private TimeSpan _requestWaitThreshold = TimeSpan.FromSeconds(30.0);

	/// <summary>The options with every member at its default.</summary>
	public static HangReportOptions Default { get; } = new();

	/// <summary>
	/// The largest number of recent messages kept for each direction; defaults to 16, and zero turns the report off.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	public int MaxRecentMessagesPerDirection
	{
		get => _maxRecentMessagesPerDirection;
		init =>
			_maxRecentMessagesPerDirection =
				value >= 0
					? value
					: throw new ArgumentOutOfRangeException(nameof(MaxRecentMessagesPerDirection), value, "The count must not be negative.");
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
	public TimeSpan RequestWaitThreshold
	{
		get => _requestWaitThreshold;
		init => _requestWaitThreshold = LanguageServerClientOptions.ValidateTimeout(value, nameof(RequestWaitThreshold));
	}
}
