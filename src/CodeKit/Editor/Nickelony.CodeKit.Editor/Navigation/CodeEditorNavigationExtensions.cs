using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Identifiers;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Navigation;

/// <summary>
/// Provides helpers that resolve document positions from offsets, that create and apply navigation locations,
/// and that attach a <see cref="NavigationHistory"/> to an editor.
/// </summary>
/// <remarks>
/// The helpers read and update the editor's document, which is thread-affine, so they must be called
/// on the editor's thread. Mapping a point of the screen to an offset needs the layout of the engine, so those helpers
/// stay with the binding.
/// </remarks>
public static class CodeEditorNavigationExtensions
{
	// The history of each editor that has one attached. The table keeps no editor alive, and the attachment is the value, so a handle can tell
	// whether it is still the one in force.
	private static readonly ConditionalWeakTable<CodeEditor, HistoryAttachment> s_attachments = [];

	/// <summary>Returns the word at a document offset, where a word is a run of identifier characters.</summary>
	/// <param name="editor">The editor to inspect.</param>
	/// <param name="offset">The zero-based document offset to inspect. Values outside the document are clamped.</param>
	/// <param name="policy">
	/// The policy for which characters form a word. Defaults to <see cref="IdentifierCharacterPolicy.Default"/>.
	/// </param>
	/// <returns>
	/// The word at <paramref name="offset"/>, or <see langword="null"/> when its character cannot be part of a word.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// <para>
	/// The word is resolved by <see cref="IdentifierOperations.FindTokenRange"/>
	/// in <see cref="IdentifierRangeMode.AtOffset"/> mode, so the preceding-token preference
	/// of <see cref="IdentifierRangeMode.Touching"/> does not apply.
	/// </para>
	/// <para>
	/// An offset at the end of the document belongs to the word that ends there, unless the document
	/// ends with a line terminator, where the probe sits on the terminator and yields <see langword="null"/>.
	/// Only <see cref="IdentifierCharacterPolicy.IsPartCharacter(char)"/> is consulted, so a run that starts
	/// with a digit is returned.
	/// </para>
	/// </remarks>
	public static string? GetWordAt(this CodeEditor editor, int offset, IdentifierCharacterPolicy? policy = null)
	{
		ArgumentNullException.ThrowIfNull(editor);

		ITextSnapshot snapshot = editor.CaptureSnapshot();

		TextRange? word = IdentifierOperations.FindTokenRange(
			snapshot,
			offset,
			policy: policy ?? IdentifierCharacterPolicy.Default,
			mode: IdentifierRangeMode.AtOffset
		);

		return word is { } span ? snapshot.GetText(span.Offset, span.Length) : null;
	}

	/// <summary>Creates a zero-length location at a one-based editor position in the editor's document.</summary>
	/// <param name="editor">The editor whose document provides the offset mapping.</param>
	/// <param name="documentUri">
	/// The URI of the target document, or <see langword="null"/> for a document that has none.
	/// </param>
	/// <param name="lineNumber">The one-based line to navigate to.</param>
	/// <param name="columnNumber">The one-based column to navigate to.</param>
	/// <returns>The created location.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// The position is clamped when the offset is calculated: a column beyond the line end maps to the position
	/// before that line's terminator. The original line number is stored as the preferred scroll line and clamped
	/// to the document's line range (at least 1) when the location is applied.
	/// </remarks>
	public static NavigationLocation CreateCaretLocation(this CodeEditor editor, DocumentUri? documentUri, int lineNumber, int columnNumber)
	{
		ArgumentNullException.ThrowIfNull(editor);

		int offset = GetOffset(editor, lineNumber, columnNumber);

		return new NavigationLocation(documentUri, CaretOffset: offset, Selection: new TextRange(offset, 0), PreferredLineNumber: lineNumber);
	}

	/// <summary>Creates a location that selects a one-based editor position range.</summary>
	/// <param name="editor">The editor whose document provides the offset mapping.</param>
	/// <param name="documentUri">
	/// The URI of the target document, or <see langword="null"/> for a document that has none.
	/// </param>
	/// <param name="startLineNumber">The one-based line of the start position.</param>
	/// <param name="startColumnNumber">The one-based column of the start position.</param>
	/// <param name="endLineNumber">The one-based line of the end position.</param>
	/// <param name="endColumnNumber">The one-based column of the end position.</param>
	/// <returns>The created location.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// Both endpoints are clamped to the document: a column beyond a line's end maps to the position
	/// before that line's terminator. If the end offset precedes the start offset, the selection is empty and collapses
	/// at the start position; the caret and the scroll position always follow the start position. The original start
	/// line number is stored as the preferred scroll line and clamped to the document's line range (at least 1)
	/// when the location is applied.
	/// </remarks>
	public static NavigationLocation CreateRangeLocation(
		this CodeEditor editor,
		DocumentUri? documentUri,
		int startLineNumber,
		int startColumnNumber,
		int endLineNumber,
		int endColumnNumber
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		int startOffset = GetOffset(editor, startLineNumber, startColumnNumber);
		int endOffset = GetOffset(editor, endLineNumber, endColumnNumber);
		int selectionLength = Math.Max(0, endOffset - startOffset);

		return new NavigationLocation(
			documentUri,
			CaretOffset: startOffset,
			Selection: new TextRange(startOffset, selectionLength),
			PreferredLineNumber: startLineNumber
		);
	}

	/// <summary>Applies a navigation location to the editor and reveals the target line.</summary>
	/// <param name="editor">The editor to update.</param>
	/// <param name="location">The location to apply.</param>
	/// <param name="focusMode">
	/// <see cref="EditorFocusMode.Focus"/> to focus the editor before applying the location;
	/// <see cref="EditorFocusMode.LeaveUnchanged"/> to leave focus unchanged.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The caret and selection offsets are clamped, and every boundary is snapped out of the interior
	/// of a CRLF terminator, between <c>\r</c> and <c>\n</c>, where a later insertion would split the pair,
	/// to the start of the terminator. Offsets are not remapped between terminator styles, so a location captured
	/// against one style can shift when the target document uses another.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The recorded caret is honored: inside a non-collapsed selection it is kept, and outside it is clamped
	/// to the nearest selection edge. A collapsed selection collapses at the recorded caret, so a caret-only location
	/// is applied unchanged.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Without a preferred line, the line of the applied selection start is scrolled into view, which is the caret
	/// line for a location that carries no selection. The reveal leaves the horizontal offset alone and needs
	/// a laid-out view, so revealing a line before the editor's template has been applied scrolls nothing.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="NavigationLocation.DocumentUri"/> is not inspected, so a location that belongs to another document
	/// is applied to <paramref name="editor"/> nonetheless. Callers that navigate across documents must activate
	/// the target document first.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public static void ApplyLocation(this CodeEditor editor, NavigationLocation location, EditorFocusMode focusMode = EditorFocusMode.Focus)
	{
		ArgumentNullException.ThrowIfNull(editor);

		NavigationLocationPlan plan = NavigationLocationPlanner.Plan(editor.CaptureSnapshot(), editor.LineCount, location);

		if (focusMode == EditorFocusMode.Focus)
			editor.Focus();

		// The selection is set first, because it puts the caret at its end, and the recorded caret is then assigned inside it.
		editor.SetSelection(plan.Selection.Offset, plan.Selection.Length);
		editor.CaretOffset = plan.CaretOffset;

		editor.RevealLine(plan.ScrollLineNumber ?? editor.GetLineNumber(plan.Selection.Offset));
	}

	/// <summary>Attaches a history to an editor, so each go-to of the editor records its jump in it.</summary>
	/// <param name="editor">The editor whose go-to navigations record their jumps.</param>
	/// <param name="history">The history that receives the jumps.</param>
	/// <returns>
	/// The attachment, which detaches the history when it is disposed; disposing an attachment
	/// that another one replaced does nothing.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/> or <paramref name="history"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// An editor has one history at a time, and a second attachment replaces the first.
	/// The go-to entry points of the language-feature controllers and the pointer navigation of the bindings
	/// begin their jump through <see cref="BeginJump"/>, so a host attaches once and passes the history to no call.
	/// A <c>NavigationHistoryObserver</c> of a binding attaches the history it reports to, so a host that observes
	/// its editors does not call this.
	/// </para>
	/// <para>
	/// The history belongs to the thread of the editor, as the editor does.
	/// </para>
	/// </remarks>
	public static IDisposable AttachNavigationHistory(this CodeEditor editor, NavigationHistory history)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(history);

		var attachment = new HistoryAttachment(editor, history);

		s_attachments.AddOrUpdate(editor, attachment);

		return attachment;
	}

	/// <summary>Begins a jump from the caret of an editor in the history that is attached to it.</summary>
	/// <param name="editor">The editor whose caret and selection are the place the jump leaves.</param>
	/// <param name="documentUri">The URI of the document the editor shows.</param>
	/// <returns>
	/// The step that a navigation completes once it showed its target,
	/// or <see langword="null"/> when no history is attached, the editor has no document, or another step
	/// of the history is pending.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/> or <paramref name="documentUri"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A navigation that opens another document begins the step before it opens that document, so the first
	/// caret of the new document is no navigation, and disposes the step when that document cannot be opened,
	/// as <see cref="NavigationHistory.BeginJump"/> says. A caller that gets <see langword="null"/> navigates
	/// all the same, and nothing is recorded.
	/// </remarks>
	public static NavigationStep? BeginJump(this CodeEditor editor, DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);

		if (!editor.HasDocument || !s_attachments.TryGetValue(editor, out HistoryAttachment? attachment))
			return null;

		return attachment.History.BeginJump(
			new NavigationLocation(documentUri, CaretOffset: editor.CaretOffset, Selection: editor.Selection, PreferredLineNumber: null)
		);
	}

	private static int GetOffset(CodeEditor editor, int lineNumber, int columnNumber)
	{
		if (!editor.HasDocument)
			throw new InvalidOperationException("The editor has no document assigned.");

		// The line is clamped to the document, and the column to the bounds of the line, so the offset always lies within the document.
		int safeLineNumber = Math.Clamp(lineNumber, 1, editor.LineCount);
		int safeColumnNumber = Math.Clamp(columnNumber, 1, editor.GetLineLength(safeLineNumber) + 1);

		return editor.GetLineOffset(safeLineNumber) + safeColumnNumber - 1;
	}

	private sealed class HistoryAttachment(CodeEditor editor, NavigationHistory history) : IDisposable
	{
		internal NavigationHistory History { get; } = history;

		public void Dispose()
		{
			if (s_attachments.TryGetValue(editor, out HistoryAttachment? current) && ReferenceEquals(current, this))
				s_attachments.Remove(editor);
		}
	}
}
