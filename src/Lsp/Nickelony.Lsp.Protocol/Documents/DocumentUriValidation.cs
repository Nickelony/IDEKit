using System.Runtime.CompilerServices;

namespace Nickelony.Lsp.Protocol;

/// <summary>Checks the document URI that a payload record requires.</summary>
internal static class DocumentUriValidation
{
	/// <summary>Returns the URI after checking that it is present.</summary>
	/// <param name="uri">The URI to check.</param>
	/// <param name="paramName">
	/// The name that a thrown exception reports, which the compiler takes from the expression that the caller passes
	/// for <paramref name="uri"/>: the constructor of a record reports its parameter, and an initializer reports
	/// <c>value</c>.
	/// </param>
	/// <returns><paramref name="uri"/>, unchanged.</returns>
	/// <exception cref="ArgumentException"><paramref name="uri"/> is empty or whitespace-only.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
	internal static string ValidateText(string? uri, [CallerArgumentExpression(nameof(uri))] string? paramName = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(uri, paramName);
		return uri;
	}
}
