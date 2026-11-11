namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// Describes what an <see cref="IIndentationPolicy"/> asks for when a line break creates a new line, as the on-enter rules of VS Code do.
/// </summary>
/// <param name="Kind">How the indentation of the new line differs from the indentation of the line above.</param>
/// <param name="AppendText">
/// The text placed after the indentation of the new line, such as a comment prefix, or <see langword="null"/> for none.
/// </param>
/// <remarks>
/// The default value keeps the indentation of the line above and appends nothing. Every kind but <see cref="EnterActionKind.Keep"/>
/// is relative to the line above, so a line whose text must stay as it is, such as a line inside a multi-line literal, takes <see cref="Keep"/>:
/// the strategy makes no edit to it, on a line break and in a range re-indent alike, and ignores <see cref="AppendText"/>.
/// </remarks>
public readonly record struct EnterAction(EnterActionKind Kind, string? AppendText = null)
{
	/// <summary>An action that keeps the indentation of the line above and appends nothing.</summary>
	public static EnterAction None => default;

	/// <summary>An action that indents the new line one unit deeper than the line above.</summary>
	public static EnterAction Indent => new(EnterActionKind.Indent);

	/// <summary>An action that indents the new line one unit shallower than the line above.</summary>
	public static EnterAction Outdent => new(EnterActionKind.Outdent);

	/// <summary>An action that leaves the line as it is, without an indentation edit.</summary>
	public static EnterAction Keep => new(EnterActionKind.Keep);

	/// <summary>
	/// An action that indents the new line and moves the text after the caret to a further line at the indentation of the line above.
	/// </summary>
	public static EnterAction IndentOutdent => new(EnterActionKind.IndentOutdent);
}
