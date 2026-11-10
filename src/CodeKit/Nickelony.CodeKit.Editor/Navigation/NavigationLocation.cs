using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Navigation;

/// <summary>Identifies a navigable position in an editor document and the preferred line for scroll restoration.</summary>
/// <param name="DocumentUri">The URI of the document the location belongs to, or <see langword="null"/> when the document has none.</param>
/// <param name="CaretOffset">The zero-based caret offset within the document.</param>
/// <param name="Selection">The selected range; an empty range is a caret without a selection.</param>
/// <param name="PreferredDocumentLine">The one-based document line the host should prefer when restoring the view, when known.</param>
/// <remarks>
/// Equality compares the navigation identity - the document under the comparer of the default <see cref="DocumentIdentityPolicy"/>, the caret offset,
/// and the selection - and ignores <see cref="PreferredDocumentLine"/>, which is view state for scroll restoration rather than part of the position.
/// Two locations without a document URI are equivalent under <see cref="IsEquivalentTo(NavigationLocation, IEqualityComparer{DocumentUri}?)"/>
/// when their offsets match, keeping identity stable for an untitled document.
/// </remarks>
public readonly record struct NavigationLocation(DocumentUri? DocumentUri, int CaretOffset, TextRange Selection, int? PreferredDocumentLine)
{
	private static readonly DocumentUriComparer s_defaultComparer = new DocumentIdentityPolicy().Comparer;

	/// <summary>Determines whether this location describes the same logical position as <paramref name="other"/>.</summary>
	/// <remarks>
	/// This overload compares documents with the comparer of the default <see cref="DocumentIdentityPolicy"/>, so a host with its own policy uses
	/// <see cref="IsEquivalentTo(NavigationLocation, IEqualityComparer{DocumentUri}?)"/> instead.
	/// </remarks>
	public bool Equals(NavigationLocation other) => IsEquivalentTo(other);

	/// <inheritdoc/>
	public override int GetHashCode() =>
		HashCode.Combine(value1: DocumentUri is null ? 0 : s_defaultComparer.GetHashCode(DocumentUri), value2: CaretOffset, value3: Selection);

	/// <summary>
	/// Determines whether this location represents the same logical position as <paramref name="other"/>, ignoring the preferred document line.
	/// </summary>
	/// <param name="other">The location to compare with.</param>
	/// <param name="documentUriComparer">
	/// Decides whether two document URIs name one document, or <see langword="null"/> to use the comparer
	/// of the default <see cref="DocumentIdentityPolicy"/>.
	/// </param>
	/// <returns><see langword="true"/> when the documents, the caret offsets and the selections match; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// A host passes the <see cref="DocumentIdentityPolicy.Comparer"/> of its own policy, so every document comparison uses one policy.
	/// </remarks>
	public bool IsEquivalentTo(NavigationLocation other, IEqualityComparer<DocumentUri>? documentUriComparer = null)
	{
		bool sameDocument =
			DocumentUri is null || other.DocumentUri is null
				? DocumentUri is null && other.DocumentUri is null
				: (documentUriComparer ?? s_defaultComparer).Equals(DocumentUri, other.DocumentUri);

		return sameDocument && CaretOffset == other.CaretOffset && Selection == other.Selection;
	}
}
