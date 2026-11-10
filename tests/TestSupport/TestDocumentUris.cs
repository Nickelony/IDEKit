using System.Collections.Concurrent;
using System.IO;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Testing;

/// <summary>Creates the document URIs that tests use as fixtures.</summary>
internal static class TestDocumentUris
{
	private static readonly ConcurrentDictionary<string, DocumentUri> s_documents = new(StringComparer.Ordinal);

	/// <summary>A document that has no file, such as a new document the user has not saved.</summary>
	internal static DocumentUri NonFile { get; } = DocumentUri.Untitled("Untitled-1");

	/// <summary>Names a fixture document the way a test spells it: by a full path, by a URI, or by a bare name.</summary>
	/// <param name="text">A fully qualified path, the text of a URI, or a name such as <c>script.lua</c>.</param>
	/// <returns>
	/// The <c>file</c> URI of a fully qualified path, the URI that the text spells, or otherwise the <c>untitled</c> URI of the name.
	/// The same text gives the same instance, because a <see cref="DocumentUri"/> has no equality of its own and a fixture that names one
	/// document twice must find it again in a dictionary.
	/// </returns>
	internal static DocumentUri Of(string text) => s_documents.GetOrAdd(text, Create);

	private static DocumentUri Create(string text)
	{
		if (Path.IsPathFullyQualified(text))
			return DocumentUri.FromLocalPath(text);

		return DocumentUri.TryParse(text, FileUriAuthorityPolicy.AllowRemote, out DocumentUri? parsed) ? parsed : DocumentUri.Untitled(text);
	}
}
