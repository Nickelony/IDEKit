using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.AutoClosing;

/// <summary>Carries the inputs of an auto-closing action resolution.</summary>
/// <param name="Snapshot">The snapshot of the document that the caret and the input belong to.</param>
/// <param name="CaretOffset">The zero-based offset of the caret in <paramref name="Snapshot"/>.</param>
/// <param name="InputText">The text that enters the editor at the caret.</param>
/// <param name="Options">The auto-closing configuration.</param>
/// <remarks>
/// <para>
/// Built on the keystroke path and passed by <see langword="in"/>, so a resolver
/// call copies nothing. The caret is clamped to the snapshot bounds. A later member arrives as an optional init-only
/// property beside the positional ones, so positional construction and deconstruction keep compiling.
/// </para>
/// <para>
/// The planner classifies the insertion point at an offset, as a string, a comment or plain code, with
/// <see cref="AutoClosingOptions.GetScopeAt"/> over <paramref name="Snapshot"/> and a clamped offset, so it can keep a
/// pair out of the kinds that <see cref="AutoClosingPair.NotIn"/> names and can leave the text of another scope out of
/// its lookahead. A <see langword="null"/> classification treats all text as code.
/// </para>
/// </remarks>
public readonly record struct AutoClosingRequest(ITextSnapshot Snapshot, int CaretOffset, string InputText, AutoClosingOptions Options)
{
	/// <summary>
	/// Whether the typed text replaces a selection, so the pair wraps it; <see langword="false"/> by default.
	/// </summary>
	/// <remarks>A wrapping request resolves only an insert, never a skip.</remarks>
	public bool IsWrappingSelection { get; init; }

	/// <summary>
	/// Tells whether the closing text at an offset was inserted and tracked by an editor-side service, or
	/// <see langword="null"/> when nothing is tracked.
	/// </summary>
	/// <remarks>
	/// The <see cref="int"/> is an offset in <see cref="Snapshot"/>. A <see langword="null"/> callback means nothing is
	/// tracked, so no closing text qualifies under <see cref="AutoClosingTrackingMode.TrackedOnly"/>. The planner calls
	/// it synchronously, on the thread that calls the planner, which is the editor thread for the binding service.
	/// </remarks>
	public Func<int, bool>? IsTrackedClosingText { get; init; }
}
