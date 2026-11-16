namespace Nickelony.Lsp.Client;

/// <summary>
/// Describes a cheap request that tells a slow server from a hung one before the client ends an unresponsive session.
/// </summary>
/// <remarks>
/// <para>
/// The method is server-specific, so a host names one that its server answers at once, such as a request
/// that returns a constant. An answer of any kind, including a JSON-RPC error response, proves that the server
/// still reads its input.
/// </para>
/// <para>
/// The client sends the probe only when the session
/// was marked unresponsive (<see cref="ILanguageServerClient.TryMarkConnectionUnresponsive"/>). A server that answers
/// within <see cref="Timeout"/> gets the graceful <c>shutdown</c> and <c>exit</c> sequence, and a server
/// that does not is terminated at once. Without a probe the client terminates an unresponsive session at once.
/// </para>
/// </remarks>
public sealed record ResponsivenessProbe
{
	private string _method = string.Empty;
	private TimeSpan _timeout = TimeSpan.FromSeconds(2.0);

	/// <summary>
	/// A probe for a server that has no cheap request of its own: a request in the <c>$/</c> namespace
	/// that no server implements.
	/// </summary>
	/// <remarks>
	/// The specification reserves the <c>$/</c> prefix for messages that depend on the implementation
	/// and requires an error response with <c>MethodNotFound</c> for a request the receiver does not know,
	/// so a server that still reads its input answers at once and does no work. A server that does not answer
	/// within <see cref="Timeout"/> is terminated, as it is without a probe.
	/// </remarks>
	public static ResponsivenessProbe UnknownRequest { get; } = new() { Method = "$/responsivenessProbe" };

	/// <summary>The method of the request that the client sends.</summary>
	/// <exception cref="ArgumentException">
	/// The assigned value is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public required string Method
	{
		get => _method;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(Method));
			_method = value;
		}
	}

	/// <summary>
	/// The parameters of the request, or <see langword="null"/> to send an empty object as the parameters.
	/// </summary>
	public object? Parameters { get; init; }

	/// <summary>The time the server has to answer the request; defaults to 2 seconds.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is zero, negative, infinite, or longer than the timer-based cancellation limit.
	/// </exception>
	/// <remarks>
	/// The time is the longest an unresponsive restart waits before it terminates the process.
	/// </remarks>
	public TimeSpan Timeout
	{
		get => _timeout;
		init => _timeout = LanguageServerClientOptions.ValidateTimeout(value, nameof(Timeout));
	}
}
