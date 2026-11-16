namespace Nickelony.Lsp.Client;

/// <summary>
/// Describes where <see cref="TcpLanguageServerTransport"/> connects and how long it waits for a server it started.
/// </summary>
/// <example>
/// <code>
/// var options = TcpLanguageServerTransportOptions.Default with { ListenTimeout = TimeSpan.FromSeconds(60) };
/// </code>
/// </example>
public sealed record TcpLanguageServerTransportOptions
{
	private string _host = "127.0.0.1";
	private TimeSpan _listenTimeout = TimeSpan.FromSeconds(30.0);

	/// <summary>The shared default options instance.</summary>
	/// <remarks>
	/// A host overrides only the members it needs with a <c>with</c> expression.
	/// </remarks>
	public static TcpLanguageServerTransportOptions Default { get; } = new();

	/// <summary>The host name or address the transport connects to; defaults to the IPv4 loopback address.</summary>
	/// <exception cref="ArgumentException">
	/// The assigned value is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// The default is the address rather than <c>localhost</c>, because a server that listens on IPv4
	/// only is not reached through an IPv6 address that <c>localhost</c> may resolve to first.
	/// </remarks>
	public string Host
	{
		get => _host;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(Host));
			_host = value;
		}
	}

	/// <summary>How long a server that the transport started may take to listen; defaults to 30 seconds.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is zero or negative.</exception>
	/// <remarks>
	/// The transport retries a refused connection until the server listens, exits or this time passes.
	/// A transport that attaches to a server that is already running tries once, because a refusal then means
	/// nothing listens.
	/// </remarks>
	public TimeSpan ListenTimeout
	{
		get => _listenTimeout;
		init =>
			_listenTimeout =
				value > TimeSpan.Zero
					? value
					: throw new ArgumentOutOfRangeException(nameof(ListenTimeout), value, "The listen timeout must be greater than zero.");
	}
}
