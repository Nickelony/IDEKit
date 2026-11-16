namespace Nickelony.Lsp.Client;

/// <summary>
/// Reports that a language server exceeded a bound of <see cref="LanguageServerOutputOptions"/>, or sent a frame header
/// that the bound cannot be applied to, which ends its session.
/// </summary>
/// <remarks>
/// The message names the bound and its value, so a log entry or the inner exception of a failed request tells the host
/// which option is involved.
/// </remarks>
internal sealed class ServerOutputLimitException : IOException
{
	/// <param name="message">The message, which names the exceeded bound.</param>
	internal ServerOutputLimitException(string message)
		: base(message) { }
}
