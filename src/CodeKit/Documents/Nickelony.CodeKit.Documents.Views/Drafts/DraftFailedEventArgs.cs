using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Drafts;

/// <summary>Carries a draft that could not be written or deleted.</summary>
public sealed class DraftFailedEventArgs : EventArgs
{
	/// <param name="documentUri">The document whose draft failed.</param>
	/// <param name="failure">Explains the failure.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="failure"/> is <see langword="null"/>.
	/// </exception>
	public DraftFailedEventArgs(DocumentUri documentUri, DocumentOperationFailure failure)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(failure);

		DocumentUri = documentUri;
		Failure = failure;
	}

	/// <summary>The document whose draft failed.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>Explains the failure, with the write or delete failure code.</summary>
	public DocumentOperationFailure Failure { get; }
}
