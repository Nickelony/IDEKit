namespace Nickelony.Lsp.Client;

/// <summary>Bounds what a language server can make the client buffer or log: a line of standard error, a frame of the protocol stream, and server text in a log line.</summary>
/// <remarks>
/// <para>
/// A session whose server exceeds the line bound or the frame bound ends, and its failure names the bound, so the client never keeps a truncated
/// line or frame in silence. A log line that exceeds its bound is cut and says so.
/// </para>
/// <para>
/// Each default is far above what the supported servers send, and <see langword="null"/> removes the bound.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var options = LanguageServerClientOptions.Default with
/// {
///     ServerOutput = ServerOutputOptions.Default with { FrameBytesMaximum = 256 * 1024 * 1024 }
/// };
/// </code>
/// </example>
public sealed record ServerOutputOptions
{
	private const int DefaultStandardErrorLineCharactersMaximum = 1024 * 1024;

	private const int DefaultFrameBytesMaximum = 64 * 1024 * 1024;

	private const int DefaultLoggedTextCharactersMaximum = 64 * 1024;

	private int? _standardErrorLineCharactersMaximum = DefaultStandardErrorLineCharactersMaximum;

	private int? _frameBytesMaximum = DefaultFrameBytesMaximum;

	private int? _loggedTextCharactersMaximum = DefaultLoggedTextCharactersMaximum;

	/// <summary>The options with every member at its default.</summary>
	public static ServerOutputOptions Default { get; } = new();

	/// <summary>The most characters one line of the server's standard error may hold; defaults to 1,048,576, and <see langword="null"/> sets no bound.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// A server that writes more characters than this without a line break ends its session. The reader holds the line while it grows, so the
	/// bound limits the memory one line can take.
	/// </remarks>
	public int? StandardErrorLineCharactersMaximum
	{
		get => _standardErrorLineCharactersMaximum;
		init => _standardErrorLineCharactersMaximum = Positive(value, nameof(StandardErrorLineCharactersMaximum));
	}

	/// <summary>The most bytes one frame of the protocol stream may hold, header block and content together; defaults to 64 MiB, and <see langword="null"/> sets no bound.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// The client compares the size a frame announces with the bound before it reads the content, so a frame past the bound ends its session
	/// after the header block and one read. A frame whose <c>Content-Length</c> header is not a plain run of digits, or that repeats the header,
	/// ends its session too, because the client could not tell how many bytes the message handler reads. The message handler buffers a frame
	/// whole, so the bound limits the memory one answer can take.
	/// </remarks>
	public int? FrameBytesMaximum
	{
		get => _frameBytesMaximum;
		init => _frameBytesMaximum = Positive(value, nameof(FrameBytesMaximum));
	}

	/// <summary>The most characters of server text one log line carries; defaults to 65,536, and <see langword="null"/> sets no bound.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// The server text is the message of a <c>window/logMessage</c> or <c>window/showMessage</c> notification, a line of standard error, and the
	/// names and URIs from the server that a warning repeats. The client cuts the text at the bound and the line states the length that it cut.
	/// </remarks>
	public int? LoggedTextCharactersMaximum
	{
		get => _loggedTextCharactersMaximum;
		init => _loggedTextCharactersMaximum = Positive(value, nameof(LoggedTextCharactersMaximum));
	}

	private static int? Positive(int? value, string propertyName) =>
		value is <= 0
			? throw new ArgumentOutOfRangeException(propertyName, value, "The bound must be a positive count, or null for no bound.")
			: value;
}
