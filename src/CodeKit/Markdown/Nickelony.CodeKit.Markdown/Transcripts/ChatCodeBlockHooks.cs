namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>The host actions that a transcript view offers on every code block of an answer.</summary>
/// <remarks>
/// A view shows a button for each action the host gives, and always shows the copy button: without a <see cref="Copy"/>
/// callback it puts the code on the clipboard. The callbacks run on the thread of the view.
/// </remarks>
public sealed class ChatCodeBlockHooks
{
	/// <summary>Copies the code, or <see langword="null"/> to put it on the clipboard.</summary>
	public Action<ChatCodeBlock>? Copy { get; init; }

	/// <summary>
	/// Inserts the code at the caret of the active editor, or <see langword="null"/> to offer no such button.
	/// </summary>
	public Action<ChatCodeBlock>? Insert { get; init; }

	/// <summary>
	/// Proposes the code as a change for the person to review, or <see langword="null"/> to offer no such button.
	/// </summary>
	public Action<ChatCodeBlock>? Propose { get; init; }
}
