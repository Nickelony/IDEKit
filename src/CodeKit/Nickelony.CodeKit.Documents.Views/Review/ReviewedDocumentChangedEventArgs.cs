using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Carries the document of a review that changed in a way the review did not make.</summary>
/// <param name="documentUri">The document that changed.</param>
public sealed class ReviewedDocumentChangedEventArgs(DocumentUri documentUri) : EventArgs
{
	/// <summary>The document whose text now differs from the text the review addressed.</summary>
	public DocumentUri DocumentUri { get; } = documentUri ?? throw new ArgumentNullException(nameof(documentUri));
}
