namespace Nickelony.CodeKit.LanguageFeatures.Folding;

/// <summary>Provides the regions of a document that an editor can fold.</summary>
/// <remarks>
/// <para>
/// Implementations must be safe to call from any thread: the request is an immutable snapshot and no UI state
/// may be touched. The call observes the supplied cancellation token, and a <see langword="null"/> request is rejected
/// with <see cref="ArgumentNullException"/>.
/// </para>
/// <para>
/// A host without a language server implements the contract over its own parser.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IFoldingRangeProvider
{
	/// <summary>Returns the folding ranges for the supplied request.</summary>
	/// <param name="request">The folding-range request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The ranges of the document in any order, an empty list when the document has nothing to fold,
	/// or <see langword="null"/> when the provider has no answer, so a host keeps the folds it shows.
	/// </returns>
	Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default);
}
