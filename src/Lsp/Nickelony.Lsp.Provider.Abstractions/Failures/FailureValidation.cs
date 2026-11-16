namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Checks the code and the message that every failure payload of the provider contract requires.</summary>
internal static class FailureValidation
{
	/// <summary>Checks that a failure carries a code and a message.</summary>
	/// <param name="code">The code of the failure.</param>
	/// <param name="message">The description of the failure.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="code"/> or <paramref name="message"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is blank.</exception>
	internal static void ValidateCodeAndMessage(string code, string message)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(code);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);
	}
}
