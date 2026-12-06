namespace Nickelony.Lsp.Client;

/// <summary>The base exception for every failure caused by an unusable language-server connection.</summary>
/// <remarks>
/// <para>
/// The family covers the failures of operations on a connection, in three cases: no ready connection is active,
/// the connection became unavailable while an operation was in flight, and the operation's outcome was discarded
/// because the connection was superseded. A failed start reports its cause through its startup result.
/// </para>
/// <para>
/// Every connection-usability failure that <see cref="ILanguageServerClient"/> reports derives from this type,
/// and this type derives from <see cref="IOException"/>, so a host can catch one type for the whole family while code
/// that already treats a connection failure as an I/O failure keeps working.
/// </para>
/// <para>
/// The client throws the derived types (<see cref="LanguageServerConnectionUnavailableException"/> and
/// <see cref="LanguageServerConnectionSupersededException"/>); the base is abstract and public so a host that surfaces
/// its own connection failure through a client-shaped boundary can derive a type that reports the same family.
/// </para>
/// </remarks>
public abstract class LanguageServerConnectionException : IOException
{
	private const string DefaultMessage = "The language server connection is unusable.";

	/// <summary>Creates an exception with the default message.</summary>
	protected LanguageServerConnectionException()
		: base(DefaultMessage) { }

	/// <param name="message">The exception message.</param>
	protected LanguageServerConnectionException(string? message)
		: base(message ?? DefaultMessage) { }

	/// <param name="message">The exception message.</param>
	/// <param name="innerException">The inner exception.</param>
	protected LanguageServerConnectionException(string? message, Exception? innerException)
		: base(message ?? DefaultMessage, innerException) { }
}
