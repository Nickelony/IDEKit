namespace Nickelony.Lsp.Client;

/// <summary>Reports how one <see cref="ILanguageServerClient.EnsureStartedAsync"/> call ended.</summary>
/// <remarks>
/// The result belongs to the caller that receives it, so concurrent callers never read each other's exception.
/// The factories build only well-formed results: <see cref="Exception"/> is set only when <see cref="Succeeded"/>
/// is <see langword="false"/>.
/// </remarks>
public sealed class LanguageServerStartupResult
{
	private LanguageServerStartupResult(bool succeeded, Exception? exception)
	{
		Succeeded = succeeded;
		Exception = exception;
	}

	/// <summary>The result of a call that left the client ready.</summary>
	public static LanguageServerStartupResult Ready { get; } = new(succeeded: true, exception: null);

	/// <summary>The result of a call that disposal ended, which reports no exception.</summary>
	/// <remarks>
	/// A server that exits during startup is a failure, so its result is a <see cref="Failed"/> one.
	/// </remarks>
	public static LanguageServerStartupResult NotReady { get; } = new(succeeded: false, exception: null);

	/// <summary>Whether the client was ready when the call returned.</summary>
	public bool Succeeded { get; }

	/// <summary>
	/// The exception that ended the attempt this call ran, or <see langword="null"/> when the call ended without one.
	/// </summary>
	public Exception? Exception { get; }

	/// <summary>Creates the result of a call whose own attempt ended with an exception.</summary>
	/// <param name="exception">The exception that ended the attempt.</param>
	/// <returns>A result that is not ready and carries <paramref name="exception"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	public static LanguageServerStartupResult Failed(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		return new LanguageServerStartupResult(succeeded: false, exception);
	}
}
