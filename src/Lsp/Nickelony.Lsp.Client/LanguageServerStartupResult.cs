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
	/// <remarks>
	/// <para>The exception states the cause of the failed start, and the call does not throw it.</para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The exception of the transport reports a launch or connect failure
	/// (<see cref="System.ComponentModel.Win32Exception"/>, <see cref="InvalidOperationException"/>,
	/// <see cref="System.Net.Sockets.SocketException"/>, or the <see cref="TimeoutException"/> of the listen bound of a
	/// TCP transport that starts the server).
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A <see cref="LanguageServerConnectionUnavailableException"/> reports a server that exits, or a connection that is lost,
	/// during startup.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A <see cref="LanguageServerResponseErrorException"/> reports an error answer to <c>initialize</c>, with its code
	/// and its message.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A <see cref="TimeoutException"/> reports that the server did not answer <c>initialize</c> within
	/// <see cref="LanguageServerClientOptions.InitializeRequestTimeout"/>.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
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
