namespace Nickelony.Toolkit.TextFiles;

/// <summary>Reports that the process cannot resolve an encoding, typically because no code-page provider is registered.</summary>
/// <remarks>
/// A <see cref="NotSupportedException"/> that names the provider to register, so a caller that catches the base type keeps working. Registering
/// the provider recovers, because nothing is cached for the failure.
/// </remarks>
public sealed class EncodingUnavailableException : NotSupportedException
{
	internal EncodingUnavailableException(string message, Exception innerException)
		: base(message, innerException) { }
}
