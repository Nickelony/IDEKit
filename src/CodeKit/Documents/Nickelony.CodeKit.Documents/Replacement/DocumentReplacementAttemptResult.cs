using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Replacement;

/// <summary>
/// Contains what one replacement of a <see cref="DocumentReplacementApplier"/> delegate produced: the store's result,
/// or the reason the delegate refused before it reached the document.
/// </summary>
/// <remarks>
/// A refused target is not applied, and its <see cref="DocumentReplacementTargetResult.Failure"/>
/// is <see cref="Failure"/>.
/// </remarks>
public sealed class DocumentReplacementAttemptResult
{
	private DocumentReplacementAttemptResult(DocumentMutationResult? storeResult, DocumentOperationFailure? failure)
	{
		StoreResult = storeResult;
		Failure = failure;
	}

	/// <summary>The store's result, or <see langword="null"/> when the delegate refused.</summary>
	public DocumentMutationResult? StoreResult { get; }

	/// <summary>Why the delegate refused, or <see langword="null"/> when it reached the document.</summary>
	public DocumentOperationFailure? Failure { get; }

	/// <summary>
	/// Whether the delegate refused before it reached the document, so <see cref="Failure"/> is set and
	/// <see cref="StoreResult"/> is <see langword="null"/>; otherwise, the store's result is set.
	/// </summary>
	[MemberNotNullWhen(true, nameof(Failure))]
	[MemberNotNullWhen(false, nameof(StoreResult))]
	public bool IsRefused => Failure is not null;

	/// <summary>Creates the result of a replacement that reached the document store.</summary>
	/// <param name="storeResult">The store's result.</param>
	/// <exception cref="ArgumentNullException"><paramref name="storeResult"/> is <see langword="null"/>.</exception>
	public static DocumentReplacementAttemptResult Reached(DocumentMutationResult storeResult)
	{
		ArgumentNullException.ThrowIfNull(storeResult);
		return new(storeResult, failure: null);
	}

	/// <summary>Creates the result of a replacement the delegate refused before it reached the document.</summary>
	/// <param name="failure">Why the delegate refused; its code comes from the package that refused.</param>
	/// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
	public static DocumentReplacementAttemptResult Refused(DocumentOperationFailure failure)
	{
		ArgumentNullException.ThrowIfNull(failure);
		return new(storeResult: null, failure);
	}
}
