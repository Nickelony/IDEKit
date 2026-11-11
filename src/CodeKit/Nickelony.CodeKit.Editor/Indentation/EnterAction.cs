namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// Describes what an <see cref="IIndentationPolicy"/> asks for when a line break creates a new line, as the on-enter rules of VS Code do.
/// </summary>
/// <param name="Kind">How the indentation of the new line differs from the indentation of the line above.</param>
/// <param name="AppendText">
/// The text placed after the indentation of the new line, such as a comment prefix, or <see langword="null"/> for none.
/// </param>
/// <remarks>
/// The default value keeps the indentation of the line above and appends nothing. The indentation is relative to the line above, so a policy
/// that needs another column returns <see cref="EnterActionKind.None"/> and leaves the line to the host.
/// </remarks>
public readonly record struct EnterAction(EnterActionKind Kind, string? AppendText = null)
{
	/// <summary>An action that keeps the indentation of the line above and appends nothing.</summary>
	public static EnterAction None => default;

	/// <summary>An action that indents the new line one unit deeper than the line above.</summary>
	public static EnterAction Indent => new(EnterActionKind.Indent);

	/// <summary>An action that indents the new line one unit shallower than the line above.</summary>
	public static EnterAction Outdent => new(EnterActionKind.Outdent);

	/// <summary>
	/// An action that indents the new line and moves the text after the caret to a further line at the indentation of the line above.
	/// </summary>
	public static EnterAction IndentOutdent => new(EnterActionKind.IndentOutdent);
}
