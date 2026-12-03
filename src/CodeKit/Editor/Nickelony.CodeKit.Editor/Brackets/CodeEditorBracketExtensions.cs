using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.CodeKit.Editor.Brackets;

/// <summary>Moves the caret of an editor between the two brackets of a pair.</summary>
public static class CodeEditorBracketExtensions
{
	/// <summary>Moves the caret to the partner of the bracket it touches.</summary>
	/// <param name="editor">The editor whose caret moves.</param>
	/// <param name="syntax">
	/// The comment syntax whose strings and comments hold no brackets; a <see langword="default"/> syntax
	/// skips nothing.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the caret touched a bracket
	/// that has a partner and moved; otherwise, <see langword="false"/>, and the caret and the selection stay.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// <para>
	/// The caret
	/// touches the bracket after it, or else the one before it, as <see cref="BracketOperations.FindAtCaret"/> says.
	/// It lands on the same side of the partner as it was on the side of the bracket, so a second call goes
	/// back where the first one started.
	/// </para>
	/// <para>
	/// The move clears the selection and scrolls the caret into view. The round, square and curly brackets pair,
	/// as <see cref="BracketOperations.StandardPairs"/> lists them.
	/// </para>
	/// </remarks>
	public static bool MoveToMatchingBracket(this CodeEditor editor, CommentSyntax syntax)
	{
		ArgumentNullException.ThrowIfNull(editor);

		CodeEditorValidation.ValidateDocument(editor);

		int caret = editor.CaretOffset;

		if (BracketOperations.FindAtCaret(BracketOperations.Scan(editor.Text, syntax), caret) is not { PartnerOffset: >= 0 } bracket)
			return false;

		bool isAfterBracket = caret > bracket.Offset;

		editor.SetSelection(bracket.PartnerOffset + (isAfterBracket ? 1 : 0), 0);
		editor.RevealCaret();

		return true;
	}
}
