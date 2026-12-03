namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// Describes what an <see cref="IIndentationPolicy"/> asks for when a line break creates a new line, as the on-enter
/// rules of VS Code do.
/// </summary>
/// <remarks>
/// The default value keeps the indentation of the line above and appends nothing. A policy starts from a preset
/// and sets the rest with a <c>with</c> expression, such as <c>EnterAction.None with { AppendText = " * " }</c>.
/// Every kind but <see cref="EnterActionKind.LeaveUnchanged"/> is relative to the line above, so a line whose text
/// must stay as it is, such as a line inside a multi-line literal, takes <see cref="LeaveUnchanged"/>. The strategy makes
/// no edit to it, on a line break and in a range re-indent alike, and ignores <see cref="AppendText"/>.
/// </remarks>
public readonly record struct EnterAction
{
	/// <summary>An action that keeps the indentation of the line above and appends nothing.</summary>
	public static EnterAction None => default;

	/// <summary>An action that indents the new line one unit deeper than the line above.</summary>
	public static EnterAction Indent => new() { Kind = EnterActionKind.Indent };

	/// <summary>An action that indents the new line one unit shallower than the line above.</summary>
	public static EnterAction Outdent => new() { Kind = EnterActionKind.Outdent };

	/// <summary>An action that leaves the line as it is, without an indentation edit.</summary>
	public static EnterAction LeaveUnchanged => new() { Kind = EnterActionKind.LeaveUnchanged };

	/// <summary>
	/// An action that indents the new line and moves the text after the caret to a further line at the indentation
	/// of the line above.
	/// </summary>
	public static EnterAction IndentOutdent => new() { Kind = EnterActionKind.IndentOutdent };

	/// <summary>How the indentation of the new line differs from the indentation of the line above.</summary>
	public EnterActionKind Kind { get; init; }

	/// <summary>
	/// The text placed after the indentation of the new line, such as a comment prefix,
	/// or <see langword="null"/> for none.
	/// </summary>
	public string? AppendText { get; init; }
}
