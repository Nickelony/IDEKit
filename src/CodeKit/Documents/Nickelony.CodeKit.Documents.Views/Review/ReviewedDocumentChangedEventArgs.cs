using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Carries the document of a review that changed in a way the review did not make.</summary>
/// <param name="documentUri">The document that changed.</param>
public sealed class ReviewedDocumentChangedEventArgs(DocumentUri documentUri) : EventArgs
{
	/// <summary>
	/// The document that changed, took another URI or closed, under the URI the review names
	/// it by until the next refresh.
	/// </summary>
	public DocumentUri DocumentUri { get; } = documentUri ?? throw new ArgumentNullException(nameof(documentUri));
}
