using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.AutoClosing;

/// <summary>Carries the inputs of a pair-deletion resolution.</summary>
/// <param name="Snapshot">The snapshot of the document that the caret belongs to.</param>
/// <param name="CaretOffset">The zero-based offset of the caret in <paramref name="Snapshot"/>.</param>
/// <param name="Options">The auto-closing configuration.</param>
/// <remarks>
/// The deletion path consumes no typed input. The caret is clamped to the snapshot bounds. A later member arrives as
/// an optional init-only property beside the positional ones, so positional construction and deconstruction keep
/// compiling.
/// </remarks>
public readonly record struct AutoClosingDeletionRequest(ITextSnapshot Snapshot, int CaretOffset, AutoClosingOptions Options)
{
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
