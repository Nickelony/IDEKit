using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Lsp.Provider;

/// <summary>Reads the document URI a server names, and drops one that is no file.</summary>
/// <remarks>
/// The provider answers a host for local files only, so every parser of a server response reads its locations here, and a location in a document
/// that is no file never reaches a host.
/// </remarks>
internal static class ServerDocumentUri
{
	/// <summary>Tries to read a document URI that names a local file.</summary>
	/// <param name="uriText">The URI text a server sent.</param>
	/// <param name="authority">Whether a <c>file</c> URI with a remote authority may become a UNC path on Windows.</param>
	/// <param name="documentUri">Receives the URI when it names a local file.</param>
	/// <returns><see langword="true"/> when the text is a <c>file</c> URI the path rules accept; otherwise, <see langword="false"/>.</returns>
	internal static bool TryGetFile(string? uriText, FileUriAuthorityPolicy authority, [NotNullWhen(true)] out DocumentUri? documentUri)
	{
		if (DocumentUri.TryParse(uriText, authority, out documentUri) && documentUri.IsFile)
			return true;

		documentUri = null;
		return false;
	}
}
