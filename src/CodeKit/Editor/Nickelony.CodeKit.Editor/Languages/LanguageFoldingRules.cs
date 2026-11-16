using System.Text.RegularExpressions;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// Describes how a language marks the regions that an editor folds, as the <c>folding</c> member of a language
/// configuration does.
/// </summary>
/// <remarks>
/// A region opens at a line that matches <see cref="MarkerStart"/> and closes
/// at the next line that matches <see cref="MarkerEnd"/>, such as a <c>#region</c> line and an <c>#endregion</c> line.
/// <see cref="OffSide"/> names a language whose blocks end where the indentation falls back, so a fold by indentation
/// suits it.
/// </remarks>
public sealed record LanguageFoldingRules
{
	/// <summary>
	/// The pattern of a line that opens a region, or <see langword="null"/> when the language has no markers.
	/// </summary>
	public Regex? MarkerStart { get; init; }

	/// <summary>
	/// The pattern of a line that closes a region, or <see langword="null"/> when the language has no markers.
	/// </summary>
	public Regex? MarkerEnd { get; init; }

	/// <summary>Whether a block of the language ends where the indentation falls back, as in Python.</summary>
	public bool OffSide { get; init; }
}
