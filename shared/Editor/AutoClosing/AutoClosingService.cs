using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIA
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using ModifierKeys = Avalonia.Input.KeyModifiers;

namespace Nickelony.CodeKit.Editor.Avalonia.AutoClosing;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using System.Windows.Input;
using ModifierKeys = System.Windows.Input.ModifierKeys;
using TextInputEventArgs = System.Windows.Input.TextCompositionEventArgs;

namespace Nickelony.CodeKit.Editor.Wpf.AutoClosing;

#endif // AVALONIA

/// <summary>
/// Applies auto-closing (including overtype), pair deletion, and selection wrapping to a <see cref="TextEditor"/>
/// for the pairs configured through <see cref="AutoClosingOptions"/>.
/// </summary>
/// <remarks>
/// <para>
/// Resolution is delegated to the editor-neutral <see cref="AutoClosingPlanner"/>: this service snapshots the document,
/// hands the snapshot and its insertion-tracking callback to the resolver, and applies the resolved action
/// as document edits. The pairs from <see cref="AutoClosingOptions.Pairs"/> are evaluated in order, and the resolution
/// gates are documented on <see cref="TryPlanAction"/>. The caret and selection are applied to the editor's document.
/// </para>
/// <para>
/// Typing existing closing text and Backspace pair deletion follow
/// <see cref="AutoClosingOptions.ClosingTextSkipTracking"/> and <see cref="AutoClosingOptions.PairDeletionTracking"/>.
/// Each defaults to <see cref="AutoClosingTrackingMode.TrackedOnly"/>, so they apply only to closing text this service
/// inserted and tracks per document. Text written through any other path is not tracked, so typing over it inserts
/// normally and Backspace is left to the editor.
/// </para>
/// <para>
/// Compose one instance per editor; insertion tracking is kept per document, so different documents
/// never share tracking state. The applying members accept the same optional <see cref="ITextEditTarget"/>
/// as the other editing helpers and apply the typed pair (or the deleted pair) through it as one batch, so a single
/// undo removes the pair; a skip action only moves the caret.
/// </para>
/// </remarks>
public sealed class AutoClosingService
{
	// The tracking state of the closing texts this service inserted, held per document; anchors keep the
	// offsets valid across edits, and the state (with the resolver callback bound to it) is released
	// with its document.
	private readonly AutoClosingInsertionTracker _tracking = new();

	// The range that a read-only section probe offers to the editor's provider. A provider sees it only for the
	// duration of the call, and does not keep it.
	private TextSegment? _probeSegment;

	/// <summary>Tries to resolve an auto-closing action for <paramref name="inputText"/> at the caret.</summary>
	/// <param name="snapshot">The document snapshot containing the caret.</param>
	/// <param name="caretOffset">
	/// The zero-based caret offset. Offsets outside the snapshot are clamped to its bounds.
	/// </param>
	/// <param name="inputText">The text being entered.</param>
	/// <param name="options">The auto-closing configuration.</param>
	/// <param name="action">
	/// The resolved
	/// action when the method returns <see langword="true"/>; otherwise, the <see langword="default"/> action,
	/// whose kind is <see cref="AutoClosingActionKind.None"/>.
	/// </param>
	/// <returns><see langword="true"/> when an action applies; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="snapshot"/>, <paramref name="inputText"/>,
	/// or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// Tracking is consulted only when <paramref name="snapshot"/> is a <see cref="TextDocumentSnapshot"/>
	/// of a document this service has recorded insertions for. Any other snapshot has no tracked closing text,
	/// so no action qualifies as <see cref="AutoClosingTrackingMode.TrackedOnly"/>. The method takes
	/// these values instead of an <see cref="AutoClosingRequest"/>, because the request carries the tracking callback
	/// that this service owns.
	/// </remarks>
	public bool TryPlanAction(ITextSnapshot snapshot, int caretOffset, string inputText, AutoClosingOptions options, out AutoClosingAction action)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(inputText);
		ArgumentNullException.ThrowIfNull(options);

		// Tracking is keyed by the source document; a snapshot captured from this service's document
		// exposes it, while any other snapshot has no tracked closing text.
		TextDocument? document = (snapshot as TextDocumentSnapshot)?.SourceDocument;

		return AutoClosingPlanner.TryPlanAction(
			new AutoClosingRequest(snapshot, caretOffset, inputText, options)
			{
				IsTrackedClosingText = _tracking.GetResolverCallback(document),
				ScopeAtOffset = BindScope(options, snapshot),
			},

			out action
		);
	}

	/// <summary>Applies the auto-closing action (if any) for text entering the editor.</summary>
	/// <param name="editor">The editor receiving the text.</param>
	/// <param name="e">The text-input event being handled.</param>
	/// <param name="options">The auto-closing configuration.</param>
	/// <param name="editTarget">
	/// The host-owned target to which the applied pair is routed, or <see langword="null"/> to edit
	/// the editor's document directly. A supplied target must satisfy the edit-target contract described
	/// by <see cref="ITextEditTarget"/>.
	/// </param>
	/// <returns>
	/// The applied action and whether it wrapped the selection;
	/// <see cref="AppliedAutoClosing.None"/> when no action applied.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="e"/>, or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// An event that is already handled,
	/// or an editor without a document, is ignored and reports <see cref="AppliedAutoClosing.None"/>.
	/// A handled event raises no <c>TextEntered</c>, so a host that reacts
	/// to typed characters also reacts to a result whose action is not <see cref="AutoClosingActionKind.None"/>. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorUsageGuide.md#programmatic-edits-and-the-edit-target-contract">usage guide</see>
	/// describes the insert, wrap, and skip behavior.
	/// </remarks>
	public AppliedAutoClosing ApplyTextEntering(
		TextEditor editor,
		TextInputEventArgs e,
		AutoClosingOptions options,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(e);
		ArgumentNullException.ThrowIfNull(options);

		// Another TextEntering subscriber (for example a completion list) already handled the input.
		if (e.Handled)
			return AppliedAutoClosing.None;

		// An editor without a document has nothing to resolve against or to insert into, so the input
		// stays unhandled and normal text input applies.
		if (editor.Document is not { } document)
			return AppliedAutoClosing.None;

		// The editor carries the entered text on a nullable property, so a null value resolves no action.
#if AVALONIA
		if (e.Text is not { } inputText)
			return AppliedAutoClosing.None;
#else
		string inputText = e.Text;
#endif

		bool wrappingSelection = editor.SelectionLength > 0;
		var snapshot = new TextDocumentSnapshot(document);

		if (
			!AutoClosingPlanner.TryPlanAction(
				new AutoClosingRequest(snapshot, CaretOffset: editor.CaretOffset, inputText, options)
				{
					IsWrappingSelection = wrappingSelection,
					IsTrackedClosingText = _tracking.GetResolverCallback(document),
					ScopeAtOffset = BindScope(options, snapshot),
				},

				out AutoClosingAction action
			)
		)
		{
			return AppliedAutoClosing.None;
		}

		return wrappingSelection
			? ApplySelectionAction(editor, e, inputText, action, editTarget)
			: ApplyAction(editor, e, inputText, action, editTarget);
	}

	/// <summary>Deletes the auto-closing pair around the caret for a plain Backspace press.</summary>
	/// <param name="editor">The editor receiving the deletion.</param>
	/// <param name="e">The keyboard event of the Backspace press.</param>
	/// <param name="options">The auto-closing configuration.</param>
	/// <param name="editTarget">
	/// The host-owned target to which the pair deletion is routed, or <see langword="null"/> to edit
	/// the editor's document directly. A supplied target must satisfy the edit-target contract described
	/// by <see cref="ITextEditTarget"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the pair was removed
	/// and <paramref name="e"/> was handled; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="e"/>, or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// Call this from a tunneling
	/// key-down handler (<c>PreviewKeyDown</c> on WPF, a <c>KeyDown</c> handler on the tunneling
	/// route on Avalonia), because the text area marks Backspace handled in its own bubbling handling and the method
	/// then does nothing. When the opening token ends at the caret and its closing text starts there, the whole pair
	/// is removed as one edit through <paramref name="editTarget"/> when one is supplied and the event
	/// is marked handled. <see cref="AutoClosingOptions.PairDeletionTracking"/> decides whether a pair qualifies. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorUsageGuide.md#programmatic-edits-and-the-edit-target-contract">usage guide</see>
	/// lists when the method does nothing.
	/// </remarks>
	public bool TryDeletePair(TextEditor editor, KeyEventArgs e, AutoClosingOptions options, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(e);
		ArgumentNullException.ThrowIfNull(options);

		if (e.Handled || e.Key != Key.Back
#if AVALONIA
			|| (e.KeyModifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0)
#else
			|| (e.KeyboardDevice.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0)
#endif
		{
			return false;
		}

		// An active selection is deleted by the editor's own Backspace handling; resolving a pair around
		// the selection's end would delete text outside the selection.
		if (editor.SelectionLength > 0)
			return false;

		// An editor without a document has no pair to delete; the editor's own Backspace applies.
		if (editor.Document is not { } document)
			return false;

		int caretOffset = document.ClampOffset(editor.CaretOffset);

		// PairDeletionTracking decides which pairs qualify: under TrackedOnly, only a closing text this service
		// inserted is removed together with its opening token.
		if (
			!AutoClosingPlanner.TryPlanPairDeletion(
				new AutoClosingDeletionRequest(
					Snapshot: new TextDocumentSnapshot(document),
					caretOffset,
					options,
					IsTrackedClosingText: _tracking.GetResolverCallback(document)
				),

				out AutoClosingPair? pair
			)
		)
		{
			return false;
		}

		int deleteStart = caretOffset - pair.Open.Length;
		int deleteLength = pair.Open.Length + pair.Close.Length;

		if (!IsRangeEditable(editor, deleteStart, deleteLength))
			return false;

		// The whole pair travels as one edit, so a single undo restores it.
		TextEditorEditApplier.ApplySingleOperation(
			editor,
			new TextEditOperation(range: new TextRange(deleteStart, deleteLength), newText: string.Empty, editIndex: 0),
			editTarget
		);

		editor.Select(deleteStart, 0);

		e.Handled = true;
		return true;
	}

	/// <summary>
	/// Binds the host's classification of text to the snapshot a request reads, or reports none when the host
	/// supplies none.
	/// </summary>
	private static Func<int, AutoClosingScopeKinds>? BindScope(AutoClosingOptions options, ITextSnapshot snapshot) =>
		options.GetScopeAt is { } getScope ? offset => getScope(snapshot, offset) : null;

	/// <summary>
	/// Dispatches a resolved action to the matching applier, ignoring actions that carry no closing text.
	/// </summary>
	/// <param name="editor">The editor receiving the change.</param>
	/// <param name="e">The text-input event being handled.</param>
	/// <param name="inputText">The text the user is entering, already known to be non-<see langword="null"/>.</param>
	/// <param name="action">The action to apply.</param>
	/// <param name="editTarget">
	/// The host-owned target to which an applied pair is routed, or <see langword="null"/> to edit the editor's
	/// document directly.
	/// </param>
	/// <returns>The applied result; <see cref="AppliedAutoClosing.None"/> when the action cannot be applied.</returns>
	private AppliedAutoClosing ApplyAction(
		TextEditor editor,
		TextInputEventArgs e,
		string inputText,
		AutoClosingAction action,
		ITextEditTarget? editTarget
	)
	{
		// Actions without closing text are ignored: None matches no case, and a malformed action
		// carries no text to apply.
		switch (action.Kind)
		{
			case AutoClosingActionKind.InsertClosingText:
				if (action.ClosingText is string closingText)
					return ApplyInsertAction(editor, e, inputText, closingText, editTarget);

				break;

			case AutoClosingActionKind.SkipExistingClosingText:
				if (action.ClosingText is string skippedText)
				{
					ApplySkipAction(editor, e, skippedText);
					return new AppliedAutoClosing(action, DidWrapSelection: false);
				}

				break;
		}

		return AppliedAutoClosing.None;
	}

	/// <summary>
	/// Inserts the typed text and the closing text as one edit (through the supplied target when one is provided),
	/// keeping the caret between them; with the built-in target the pair travels as one undo step, so a single undo
	/// removes or restores the whole pair.
	/// </summary>
	private AppliedAutoClosing ApplyInsertAction(
		TextEditor editor,
		TextInputEventArgs e,
		string inputText,
		string closingText,
		ITextEditTarget? editTarget
	)
	{
		// The caret offset is clamped to the document, matching the pair-deletion path: an offset left
		// outside the document must not reach the read-only check or the pending edit.
		int caretOffset = editor.Document.ClampOffset(editor.CaretOffset);

		// The editor refuses edits inside a read-only section; let normal text input apply the same
		// policy instead of inserting the pair through a direct document edit.
		if (!editor.TextArea.ReadOnlySectionProvider.CanInsert(caretOffset))
			return AppliedAutoClosing.None;

		// The typed text and the closing text are applied as one edit, so a single undo removes the pair.
		TextEditorEditApplier.ApplySingleOperation(
			editor,
			new TextEditOperation(range: new TextRange(caretOffset, 0), newText: inputText + closingText, editIndex: 0),
			editTarget
		);

		int documentLength = editor.Document.TextLength;
		int caretAfterPair = Math.Min(caretOffset + inputText.Length, documentLength);

		editor.Select(caretAfterPair, 0);

		// The inserted closing text is tracked so the default tracking mode can recognize it later,
		// but only when it is actually present: a supplied target that did not publish the edit into the
		// editor's document would otherwise register an anchor over text that is not there.
		if (DocumentTextProbe.MatchesAt(editor.Document, caretAfterPair, closingText))
			_tracking.Track(editor.Document, caretAfterPair, closingText);

		e.Handled = true;

		return new AppliedAutoClosing(AutoClosingAction.CreateInsert(closingText), DidWrapSelection: false);
	}

	/// <summary>Moves the caret past existing closing text and marks the event handled.</summary>
	/// <param name="editor">The editor receiving the skip.</param>
	/// <param name="e">The text-input event being handled.</param>
	/// <param name="skippedText">The existing closing text to move past.</param>
	private static void ApplySkipAction(TextEditor editor, TextInputEventArgs e, string skippedText)
	{
		editor.CaretOffset += skippedText.Length;
		e.Handled = true;
	}

	/// <summary>
	/// Applies an insert action to a non-empty selection by wrapping the selection in the typed opening token
	/// and the closing text, keeping the enclosed text selected.
	/// </summary>
	/// <remarks>
	/// A selection of other quote characters is still wrapped; a host that follows
	/// an editor disabling wrapping for cross-quote cases must apply that policy in its own selection handling.
	/// Wrapping replaces the whole selection, so it applies only when the editor's read-only section provider
	/// allows replacing the whole range, and the wrap travels as one edit through the supplied target, so a single undo
	/// removes it.
	/// </remarks>
	private AppliedAutoClosing ApplySelectionAction(
		TextEditor editor,
		TextInputEventArgs e,
		string inputText,
		AutoClosingAction action,
		ITextEditTarget? editTarget
	)
	{
		if (action.Kind != AutoClosingActionKind.InsertClosingText || action.ClosingText is not string closingText)
			return AppliedAutoClosing.None;

		// The selected text, start and length of a column selection describe the span around the whole block,
		// so each part of the block is wrapped on its own.
		if (editor.TextArea.Selection is RectangleSelection columns)
			return ApplyColumnSelectionAction(editor, e, inputText, closingText, columns, editTarget);

		string selectedText = editor.SelectedText;

		if (
			string.IsNullOrWhiteSpace(selectedText)
			|| (string.Equals(selectedText, inputText, StringComparison.Ordinal) && string.Equals(closingText, inputText, StringComparison.Ordinal))
		)
		{
			return AppliedAutoClosing.None;
		}

		int selectionStart = editor.SelectionStart;
		int selectionLength = editor.SelectionLength;

		if (!IsRangeEditable(editor, selectionStart, selectionLength))
			return AppliedAutoClosing.None;

		// The enclosed text stays selected, so consecutive wraps nest around it.
		TextEditorEditApplier.ApplySingleOperation(
			editor,

			new TextEditOperation(
				range: new TextRange(selectionStart, selectionLength),
				newText: inputText + selectedText + closingText,
				editIndex: 0
			),

			editTarget
		);

		int documentLength = editor.Document.TextLength;
		int wrappedStart = Math.Min(selectionStart + inputText.Length, documentLength);
		int wrappedLength = Math.Min(selectedText.Length, documentLength - wrappedStart);

		editor.Select(wrappedStart, wrappedLength);

		// The inserted closing text of the wrap is tracked the same way as a typed pair, and only when the
		// wrap is present in the editor's document (see the typed-pair path).
		if (DocumentTextProbe.MatchesAt(editor.Document, wrappedStart + wrappedLength, closingText))
			_tracking.Track(editor.Document, wrappedStart + wrappedLength, closingText);

		e.Handled = true;

		return new AppliedAutoClosing(AutoClosingAction.CreateInsert(closingText), DidWrapSelection: true);
	}

	/// <summary>
	/// Wraps each non-empty part of a column selection in the typed opening token and the closing text, as one edit,
	/// and restores a column selection over the enclosed text.
	/// </summary>
	/// <remarks>
	/// The same gates apply as to a stream selection, taken over the parts: nothing is wrapped when every part
	/// is whitespace or only repeats the typed quote text, or when the editor's read-only section provider refuses
	/// to replace a part wholesale. A single undo removes the wrap of every part.
	/// </remarks>
	private AppliedAutoClosing ApplyColumnSelectionAction(
		TextEditor editor,
		TextInputEventArgs e,
		string inputText,
		string closingText,
		RectangleSelection columns,
		ITextEditTarget? editTarget
	)
	{
		TextDocument document = editor.Document;

		SelectionSegment[] parts = [.. columns.Segments.Where(part => part.Length > 0).OrderBy(part => part.StartOffset)];

		string[] texts = [.. parts.Select(part => document.GetText(part.StartOffset, part.Length))];

		if (
			texts.All(string.IsNullOrWhiteSpace)
			|| (
				texts.All(text => string.Equals(text, inputText, StringComparison.Ordinal))
				&& string.Equals(closingText, inputText, StringComparison.Ordinal)
			)
			|| parts.Any(part => !IsRangeEditable(editor, part.StartOffset, part.Length))
		)
		{
			return AppliedAutoClosing.None;
		}

		TextViewPosition start = columns.StartPosition;
		TextViewPosition end = columns.EndPosition;

		var operations = new List<TextEditOperation>(parts.Length);

		for (int index = 0; index < parts.Length; index++)
		{
			operations.Add(
				new TextEditOperation(
					range: new TextRange(parts[index].StartOffset, parts[index].Length),
					newText: inputText + texts[index] + closingText,
					editIndex: index
				)
			);
		}

		TextEditorEditApplier.ApplyBatch(editor, operations, editTarget);

		// The corners move right by the opening token, so the columns keep enclosing the text of each part.
		editor.TextArea.Selection = new RectangleSelection(
			editor.TextArea,
			ShiftColumn(document, start, inputText.Length),
			ShiftColumn(document, end, inputText.Length)
		);

		// The closing text of each wrap is tracked like a typed pair, and only where it is present in the document.
		int shift = 0;

		foreach (SelectionSegment part in parts)
		{
			int closingOffset = part.EndOffset + shift + inputText.Length;

			if (DocumentTextProbe.MatchesAt(document, closingOffset, closingText))
				_tracking.Track(document, closingOffset, closingText);

			shift += inputText.Length + closingText.Length;
		}

		e.Handled = true;

		return new AppliedAutoClosing(AutoClosingAction.CreateInsert(closingText), DidWrapSelection: true);
	}

	/// <summary>
	/// Moves a corner of a column selection right by <paramref name="columnCount"/> characters, within its line.
	/// </summary>
	private static TextViewPosition ShiftColumn(TextDocument document, TextViewPosition position, int columnCount)
	{
		int column = Math.Clamp(position.Column + columnCount, 1, document.GetLineByNumber(position.Line).Length + 1);

		return position.VisualColumn < 0
			? new TextViewPosition(position.Line, column)
			: new TextViewPosition(position.Line, column, position.VisualColumn + columnCount);
	}

	/// <summary>Returns the number of closing texts currently tracked for <paramref name="document"/>.</summary>
	/// <param name="document">The document to inspect.</param>
	/// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Stale entries are retired before the count is read, so the value reflects the closing texts
	/// that are still present.
	/// </remarks>
	internal int GetTrackedClosingTextCount(TextDocument document) => _tracking.GetTrackedCount(document);

	/// <summary>
	/// Determines whether the read-only section provider allows replacing the whole range, so pair deletion
	/// and selection wrapping never apply to a partially or fully read-only range.
	/// </summary>
	private bool IsRangeEditable(TextEditor editor, int startOffset, int length)
	{
		// The probe segment is taken out of the field for the call and put back afterwards, so a probe allocates no segment,
		// and a provider that re-enters the service, or a second thread, gets a segment of its own.
		TextSegment rangeSegment = Interlocked.Exchange(ref _probeSegment, null) ?? new TextSegment();

		try
		{
			rangeSegment.StartOffset = startOffset;
			rangeSegment.EndOffset = startOffset + length;

			foreach (ISegment deletable in editor.TextArea.ReadOnlySectionProvider.GetDeletableSegments(rangeSegment))
			{
				if (deletable.Offset == startOffset && deletable.EndOffset == startOffset + length)
					return true;
			}

			return false;
		}
		finally
		{
			_probeSegment = rangeSegment;
		}
	}
}
