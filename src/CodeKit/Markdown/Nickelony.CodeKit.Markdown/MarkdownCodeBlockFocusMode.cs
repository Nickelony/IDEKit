namespace Nickelony.CodeKit.Markdown;

/// <summary>Whether an embedded code block takes keyboard focus, and whether Tab reaches it.</summary>
/// <remarks>
/// A code block is read-only, so focus gives a person keyboard selection and copy and never editing.
/// The mode is independent of <see cref="MarkdownRenderOptions.AllowCodeBlockSelection"/>, which governs the mouse.
/// The enum can grow, so a consumer that switches over it keeps a default branch.
/// </remarks>
public enum MarkdownCodeBlockFocusMode
{
	/// <summary>A code block never takes focus, so keyboard copy is not available.</summary>
	None = 0,

	/// <summary>
	/// A code block takes focus when the host focuses it or, with mouse selection allowed,
	/// when a person clicks it, and Tab skips it.
	/// </summary>
	Focusable = 1,

	/// <summary>A code block takes focus and is a stop of the Tab order, in the order of the content.</summary>
	TabStop = 2,
}
