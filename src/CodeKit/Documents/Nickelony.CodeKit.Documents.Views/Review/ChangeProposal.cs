using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Proposes the complete new text of one document for a person to review.</summary>
/// <param name="DocumentUri">The tracked document the proposal changes.</param>
/// <param name="ProposedText">
/// The text the document would hold if the person accepted every hunk. It uses the line terminators of the document,
/// because a line compares with its terminator, so a proposal with another style differs on every line.
/// </param>
public sealed record ChangeProposal(DocumentUri DocumentUri, string ProposedText)
{
	/// <summary>The tracked document the proposal changes; never <see langword="null"/>.</summary>
	public DocumentUri DocumentUri { get; init; } = DocumentUri ?? throw new ArgumentNullException(nameof(DocumentUri));

	/// <summary>
	/// The text the document would hold if the person accepted every hunk; never <see langword="null"/>.
	/// </summary>
	public string ProposedText { get; init; } = ProposedText ?? throw new ArgumentNullException(nameof(ProposedText));
}
