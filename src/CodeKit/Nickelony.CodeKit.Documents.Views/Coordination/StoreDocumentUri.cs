using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Converts between the document id of the store, a normalized local path, and the <see cref="DocumentUri"/> of the language features.
/// </summary>
/// <remarks>
/// The store names a document by its path, so a document the language features name by a URI that is no file has no id:
/// the conversion reads its text, which no store document carries, so the edit that names it plans no change and reports the document as untracked.
/// </remarks>
internal static class StoreDocumentUri
{
	/// <summary>Returns the URI of a store document.</summary>
	/// <param name="documentId">The normalized local path that identifies the document in the store.</param>
	/// <returns>The <c>file</c> URI of the path.</returns>
	internal static DocumentUri FromDocumentId(string documentId) => DocumentUri.FromLocalPath(documentId);

	/// <summary>Returns the store id that a document URI stands for.</summary>
	/// <param name="documentUri">The URI the language features use for a document.</param>
	/// <returns>The normalized local path of a <c>file</c> URI, or the text of any other URI.</returns>
	internal static string ToDocumentId(DocumentUri documentUri) => documentUri.LocalPath ?? documentUri.ToString();
}
