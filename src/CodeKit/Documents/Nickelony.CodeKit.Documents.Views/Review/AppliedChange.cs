using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Names a change that a tracked document already holds, with the text the document held before it.</summary>
/// <param name="DocumentUri">The tracked document the change was applied to.</param>
/// <param name="BeforeText">
/// The text the document held before the change. It uses the line terminators of the document, because a line compares
/// with its terminator.
/// </param>
public sealed record AppliedChange(DocumentUri DocumentUri, string BeforeText)
{
	/// <summary>The tracked document the change was applied to; never <see langword="null"/>.</summary>
	public DocumentUri DocumentUri { get; init; } = DocumentUri ?? throw new ArgumentNullException(nameof(DocumentUri));

	/// <summary>The text the document held before the change; never <see langword="null"/>.</summary>
	public string BeforeText { get; init; } = BeforeText ?? throw new ArgumentNullException(nameof(BeforeText));
}
