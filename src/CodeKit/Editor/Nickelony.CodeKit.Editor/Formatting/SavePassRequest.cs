using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Formatting;

/// <summary>Carries the inputs of the pass before a save.</summary>
/// <param name="Snapshot">The text the pass plans against.</param>
/// <param name="Options">What the pass changes.</param>
/// <remarks>
/// A <see langword="default"/> instance has a <see langword="null"/> snapshot and <see langword="null"/> options,
/// which the planner rejects.
/// </remarks>
public readonly record struct SavePassRequest(ITextSnapshot Snapshot, SavePassOptions Options)
{
	/// <summary>The offsets of the carets in <see cref="Snapshot"/>, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// A line that holds a caret, including one at the end of the line, keeps its trailing whitespace.
	/// An offset outside the text is clamped to it.
	/// </remarks>
	public IReadOnlyList<int>? CaretOffsets { get; init; }

	/// <summary>
	/// The terminator that the final newline takes
	/// when the text has none, or <see langword="null"/> for <see cref="Environment.NewLine"/>.
	/// </summary>
	/// <remarks>
	/// A host that records a style for a text with no line terminator passes the answer
	/// of the detector here. <see cref="LineTerminatorStyle.Mixed"/> and <see cref="LineTerminatorStyle.None"/>
	/// name no single terminator, so a fallback ignores them and counts them as <see langword="null"/>, where a setting
	/// that names the terminator to write rejects them.
	/// </remarks>
	public LineTerminatorStyle? FallbackLineTerminator { get; init; }
}
