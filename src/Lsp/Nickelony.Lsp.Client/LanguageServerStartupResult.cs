namespace Nickelony.Lsp.Client;

/// <summary>Reports how one <see cref="ILanguageServerClient.EnsureStartedAsync"/> call ended.</summary>
/// <remarks>
/// The result belongs to the caller that receives it, so concurrent callers never read each other's failure. The factories build only
/// well-formed results: <see cref="Failure"/> is set only when <see cref="Succeeded"/> is <see langword="false"/>.
/// </remarks>
public sealed class LanguageServerStartupResult
{
	private LanguageServerStartupResult(bool succeeded, Exception? failure)
	{
		Succeeded = succeeded;
		Failure = failure;
	}

	/// <summary>The result of a call that left the client ready.</summary>
	public static LanguageServerStartupResult Ready { get; } = new(succeeded: true, failure: null);

	/// <summary>The result of a call that left the client not ready without an exception to report, such as a call that disposal ended.</summary>
	public static LanguageServerStartupResult NotReady { get; } = new(succeeded: false, failure: null);

	/// <summary>Whether the client was ready when the call returned.</summary>
	public bool Succeeded { get; }

	/// <summary>The exception that ended the attempt this call ran, or <see langword="null"/> when the call ended without one.</summary>
	public Exception? Failure { get; }

	/// <summary>Creates the result of a call whose own attempt ended with an exception.</summary>
	/// <param name="failure">The exception that ended the attempt.</param>
	/// <returns>A result that is not ready and carries <paramref name="failure"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
	public static LanguageServerStartupResult Failed(Exception failure)
	{
		ArgumentNullException.ThrowIfNull(failure);

		return new LanguageServerStartupResult(succeeded: false, failure);
	}
}
