namespace Nickelony.CodeKit.Text.Editing;

/// <summary>Applies validated text operations to a host-owned document target.</summary>
/// <remarks>
/// The target holds the caller's document content when the call is made, applies synchronously,
/// publishes the result before returning, and applies the whole batch as one user-visible
/// undo step (or documents its own granularity). A failure such as an out-of-range offset may surface after earlier
/// operations were applied. Offsets are valid only for the content they were prepared against, so compare the captured
/// version before applying or use <see cref="ITextEditVersionTarget.TryApply(PreparedTextEdits, long)"/> to check
/// and apply as one step.
/// Members added after 1.0 arrive as default interface members, so a target that the host wrote keeps compiling.
/// </remarks>
public interface ITextEditTarget
{
	/// <summary>
	/// The whole current content of the target, which a caller compares with the content its edits were prepared for.
	/// </summary>
	string Text { get; }

	/// <summary>
	/// Applies the batch to the target as described in the interface remarks; checks no version, see
	/// <see cref="ITextEditVersionTarget.TryApply(PreparedTextEdits, long)"/>.
	/// </summary>
	/// <param name="edits">The prepared edits to apply as one batch.</param>
	/// <exception cref="ArgumentNullException"><paramref name="edits"/> is <see langword="null"/>.</exception>
	void Apply(PreparedTextEdits edits);
}
