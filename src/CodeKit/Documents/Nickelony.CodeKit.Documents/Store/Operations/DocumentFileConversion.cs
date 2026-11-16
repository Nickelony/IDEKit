using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>Converts between the file paths a caller names and the <c>file</c> URIs the store tracks.</summary>
internal static class DocumentFileConversion
{
	/// <summary>Normalizes a path and builds the <c>file</c> URI of the result.</summary>
	/// <param name="path">The path, in the caller's spelling.</param>
	/// <param name="documentUri">
	/// Receives the URI; its <see cref="DocumentUri.LocalPath"/> is the normalized path.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the path normalizes to a fully qualified path and a URI
	/// builds from it; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool TryCreate([NotNullWhen(true)] string? path, [NotNullWhen(true)] out DocumentUri? documentUri)
	{
		documentUri = null;

		if (string.IsNullOrWhiteSpace(path) || !LocalPath.TryNormalize(path, out string normalizedPath))
			return false;

		try
		{
			documentUri = DocumentUri.FromLocalPath(normalizedPath);
			return true;
		}
		catch (UriFormatException)
		{
			return false;
		}
	}

	/// <summary>Returns the normalized local path of a tracked document.</summary>
	/// <param name="documentUri">The URI of a document the store tracks.</param>
	/// <returns>The path of the <c>file</c> URI.</returns>
	/// <exception cref="InvalidOperationException">
	/// The URI is no <c>file</c> URI, so the document has no file. An operation that needs the file checks
	/// for it first.
	/// </exception>
	internal static string GetFilePath(this DocumentUri documentUri) =>
		documentUri.LocalPath ?? throw new InvalidOperationException("The document has no file.");
}
