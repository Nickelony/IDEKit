using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>Describes the inputs required to compute the desired indentation for one line.</summary>
/// <remarks>
/// <para>
/// Carries the two line texts, the indentation unit, and the smart-indent flag, so a policy derives what it needs
/// from the same primitives as the consumer's strategy. <see cref="CurrentLineText"/> includes its leading whitespace;
/// a <see langword="default"/> instance carries <see langword="null"/> text members.
/// </para>
/// <para>
/// <see cref="Snapshot"/> and <see cref="PreviousLineOffset"/> give a policy the text above the previous line,
/// which a rule needs when the line alone cannot tell code from a comment. A host that passes only the line texts
/// leaves them unset, and such a rule then does not apply.
/// </para>
/// </remarks>
public readonly record struct IndentationRequest(string PreviousLineText, string CurrentLineText, string IndentationUnit, bool UseSmartIndent)
{
	/// <summary>
	/// The document that holds the previous line, or <see langword="null"/> when the host passes only the line texts.
	/// </summary>
	public ITextSnapshot? Snapshot { get; init; }

	/// <summary>
	/// The zero-based offset in <see cref="Snapshot"/> where <see cref="PreviousLineText"/> starts;
	/// meaningful only with a snapshot.
	/// </summary>
	public int PreviousLineOffset { get; init; }
}
