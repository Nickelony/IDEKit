using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Navigation;

/// <summary>
/// Identifies a navigable position in an editor document and the preferred line for scroll restoration.
/// </summary>
/// <param name="DocumentUri">
/// The URI of the document the location belongs to, or <see langword="null"/> when the document has none.
/// </param>
/// <param name="CaretOffset">The zero-based caret offset within the document.</param>
/// <param name="Selection">The selected range; an empty range is a caret without a selection.</param>
/// <param name="PreferredLineNumber">
/// The one-based document line the host should prefer when restoring the view, when known; <see langword="null"/>
/// by default, which names no line.
/// </param>
/// <remarks>
/// Equality compares
/// the navigation identity - the document by its <see cref="Nickelony.Toolkit.LocalPaths.DocumentUri"/> equality,
/// the caret offset, and the selection - and ignores <see cref="PreferredLineNumber"/>,
/// which is view state for scroll restoration rather than part of the position. Two locations without a document
/// URI match when their offsets and selections match. A host whose identity policy folds case compares
/// with <see cref="IsEquivalentTo(NavigationLocation, DocumentIdentityPolicy)"/> instead.
/// </remarks>
public readonly record struct NavigationLocation(DocumentUri? DocumentUri, int CaretOffset, TextRange Selection, int? PreferredLineNumber = null)
{
	/// <summary>
	/// Determines whether this location describes the same logical position as <paramref name="other"/>.
	/// </summary>
	/// <remarks>
	/// The documents match when their URIs are equal, so two spellings of one path that differ by case
	/// are two documents here; compare with <see cref="IsEquivalentTo(NavigationLocation, DocumentIdentityPolicy)"/>
	/// to apply the policy of a host.
	/// </remarks>
	public bool Equals(NavigationLocation other) =>
		DocumentUri == other.DocumentUri && CaretOffset == other.CaretOffset && Selection == other.Selection;

	/// <inheritdoc/>
	public override int GetHashCode() => HashCode.Combine(DocumentUri, CaretOffset, Selection);

	/// <summary>
	/// Determines whether this location represents the same logical position as <paramref name="other"/>,
	/// ignoring the preferred line number.
	/// </summary>
	/// <param name="other">The location to compare with.</param>
	/// <param name="identityPolicy">Decides whether two document URIs name one document.</param>
	/// <returns>
	/// <see langword="true"/> when the documents, the caret offsets
	/// and the selections match; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="identityPolicy"/> is <see langword="null"/>.</exception>
	public bool IsEquivalentTo(NavigationLocation other, DocumentIdentityPolicy identityPolicy)
	{
		ArgumentNullException.ThrowIfNull(identityPolicy);

		bool sameDocument =
			DocumentUri is null || other.DocumentUri is null
				? DocumentUri is null && other.DocumentUri is null
				: identityPolicy.Comparer.Equals(DocumentUri, other.DocumentUri);

		return sameDocument && CaretOffset == other.CaretOffset && Selection == other.Selection;
	}
}
