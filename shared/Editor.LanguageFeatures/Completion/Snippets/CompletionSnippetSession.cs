using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIA
using Avalonia.Input;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Editing;
using System.Windows.Input;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>
/// Drives one inserted snippet in a text area: its keys, its mirrors, its tabstop marks, and the end of the session.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="SnippetSession"/> decides where each tabstop is and which edits keep the repeats of a tabstop equal.
/// This type feeds it the changes and the caret of the editor, applies the edits it returns in the undo step
/// of the user's edit, selects the tabstop that Tab reaches, and ends the session when the model does. A stacked input
/// handler owns Tab, Shift+Tab, Enter and Esc until the session ends, and the editor's own input handling resumes
/// after that.
/// </para>
/// <para>
/// A text area has at most one session, so a snippet that is committed while one runs replaces it.
/// </para>
/// </remarks>
internal sealed class CompletionSnippetSession
{
	private static readonly ConditionalWeakTable<TextArea, CompletionSnippetSession> s_sessions = [];

	private readonly TextArea _textArea;
	private readonly CodeEditor _editor;
	private readonly TextDocument? _document;
	private readonly SnippetSession _model;
	private readonly SnippetInputHandler _inputHandler;
	private readonly DocumentHighlightRenderer _renderer;
	private readonly List<TextChange> _changes = [];

	private bool _isEnded;

	// Set while the session moves the selection or applies its own edits, so the events they raise are not read as the user's.
	private bool _isMoving;
	private bool _isApplying;

	// A change reaches the model once the whole update that holds it ended, so the caret that moves inside the update waits for it.
	private bool _isUpdating;
	private bool _hasCaretMoved;

	private CompletionSnippetSession(TextArea textArea, CodeEditor editor, SnippetSession model)
	{
		_textArea = textArea;
		_editor = editor;
		_document = textArea.Document;
		_model = model;
		_inputHandler = new SnippetInputHandler(this);
		_renderer = new DocumentHighlightRenderer(textArea.TextView);

		textArea.TextView.BackgroundRenderers.Add(_renderer);

		_editor.TextEdited += HandleTextEdited;
		_editor.TextChanged += HandleTextChanged;
		_editor.CaretMoved += HandleCaretMoved;
		_editor.DocumentReplaced += HandleDocumentReplaced;

		if (_document is not null)
		{
			_document.UpdateStarted += HandleUpdateStarted;
			_document.UpdateFinished += HandleUpdateFinished;
		}
	}

	/// <summary>Ends the session of a text area, if it has one.</summary>
	/// <param name="textArea">The text area whose session ends.</param>
	internal static void EndOf(TextArea textArea)
	{
		if (s_sessions.TryGetValue(textArea, out CompletionSnippetSession? session))
			session.End();
	}

	/// <summary>Starts driving a snippet that the commit inserted.</summary>
	/// <param name="textArea">The text area that holds the snippet's text.</param>
	/// <param name="editor">The editor contract of the control that owns <paramref name="textArea"/>.</param>
	/// <param name="model">The session of the snippet, whose ranges address the document as the commit left it.</param>
	/// <param name="selectFirstTabstop">
	/// Whether the first tabstop is selected, or the caret goes to the final tabstop, where the character that a typed
	/// commit character inserts next lands.
	/// </param>
	internal static void Start(TextArea textArea, CodeEditor editor, SnippetSession model, bool selectFirstTabstop)
	{
		var session = new CompletionSnippetSession(textArea, editor, model);

		s_sessions.AddOrUpdate(textArea, session);
		textArea.PushStackedInputHandler(session._inputHandler);

		if (selectFirstTabstop)
			session.Select(model.MoveNext());
		else
			session.Select(TextRange.FromBounds(model.FinalRange.EndOffset, model.FinalRange.EndOffset));

		session.Refresh();
	}

	// Tab and Shift+Tab: the next or the previous tabstop, and the final tabstop after the last one.
	private void Move(bool isForward)
	{
		if (_isEnded)
			return;

		TextRange range = isForward ? _model.MoveNext() : _model.MovePrevious();

		if (_model.IsEnded)
		{
			End();
			Select(range);

			return;
		}

		Select(range);
		Refresh();
	}

	// Enter: the caret goes to where the final tabstop ends.
	private void Finish()
	{
		if (_isEnded)
			return;

		int caret = _model.Finish();

		End();
		Select(TextRange.FromBounds(caret, caret));
	}

	private void End()
	{
		if (_isEnded)
			return;

		_isEnded = true;

		_model.End();

		_editor.TextEdited -= HandleTextEdited;
		_editor.TextChanged -= HandleTextChanged;
		_editor.CaretMoved -= HandleCaretMoved;
		_editor.DocumentReplaced -= HandleDocumentReplaced;

		if (_document is not null)
		{
			_document.UpdateStarted -= HandleUpdateStarted;
			_document.UpdateFinished -= HandleUpdateFinished;
		}

		if (s_sessions.TryGetValue(_textArea, out CompletionSnippetSession? current) && ReferenceEquals(current, this))
			_ = s_sessions.Remove(_textArea);

		_textArea.TextView.BackgroundRenderers.Remove(_renderer);
		_textArea.TextView.InvalidateLayer(_renderer.Layer);

		// Popping the handler detaches it, which ends the session again; the flag above makes that a no-op.
		_textArea.PopStackedInputHandler(_inputHandler);
	}

	private void Select(TextRange range)
	{
		_isMoving = true;

		try
		{
			_editor.SetSelection(range.Offset, range.Length);
			_editor.RevealCaret();
		}
		finally
		{
			_isMoving = false;
		}
	}

	// The current tabstop is drawn in the read color and the others in the text color of the highlight renderer.
	private void Refresh()
	{
		if (_isEnded)
			return;

		int? active = _model.ActiveIndex;

		_renderer.SetHighlights([
			.. _model.Placeholders.Select(placeholder => new DocumentHighlight(
				placeholder.Range,
				placeholder.Index == active ? DocumentHighlightKind.Read : DocumentHighlightKind.Text
			)),
		]);
	}

	private void HandleTextEdited(object? sender, TextEditedEventArgs e)
	{
		if (!_isApplying)
			_changes.AddRange(e.Changes);
	}

	// The update still holds its undo step here, so the edits of the session join the edit of the user. Those edits raise their own change
	// events, which the flag drops, and the caret waits here too so the model sees the text before the caret.
	private void HandleTextChanged(object? sender, EventArgs e)
	{
		if (_isEnded || _changes.Count == 0)
			return;

		TextChange[] changes = [.. _changes];

		_changes.Clear();

		IReadOnlyList<TextIncrementalEdit> edits = _model.HandleTextChanged(changes, _editor.CaptureSnapshot());

		if (_model.IsEnded)
		{
			End();
			return;
		}

		if (edits.Count > 0 && !TryApply(edits))
		{
			End();
			return;
		}

		_hasCaretMoved = false;

		FollowCaret();
	}

	private bool TryApply(IReadOnlyList<TextIncrementalEdit> edits)
	{
		TextEditPreparationResult prepared = TextEditKernel.Prepare(_editor.CaptureSnapshot(), edits);

		if (!prepared.Succeeded)
			return false;

		_isApplying = true;

		try
		{
			_editor.EditTarget.Apply(prepared.Edits);
			return true;
		}
		catch (InvalidOperationException)
		{
			// The editor lost its document, so the session has nothing left to mirror into; the user's own edit stands.
			return false;
		}
		finally
		{
			_isApplying = false;
		}
	}

	private void HandleCaretMoved(object? sender, EventArgs e)
	{
		if (_isMoving || _isApplying)
			return;

		if (_isUpdating)
			_hasCaretMoved = true;
		else
			FollowCaret();
	}

	private void FollowCaret()
	{
		if (_isEnded)
			return;

		_model.HandleCaretMoved(_editor.CaretOffset);

		if (_model.IsEnded)
			End();
		else
			Refresh();
	}

	private void HandleUpdateStarted(object? sender, EventArgs e) => _isUpdating = true;

	private void HandleUpdateFinished(object? sender, EventArgs e)
	{
		_isUpdating = false;

		if (!_hasCaretMoved)
			return;

		_hasCaretMoved = false;

		FollowCaret();
	}

	private void HandleDocumentReplaced(object? sender, EventArgs e) => End();

	/// <summary>Takes Tab, Shift+Tab, Enter and Esc from the text area while the session runs.</summary>
	/// <remarks>
	/// The text area offers each preview key press to its stacked input handlers before any command binding runs,
	/// so a key that this handler uses never reaches the editor. The text area detaches the handler
	/// when it pops the stack, which ends the session.
	/// </remarks>
	private sealed class SnippetInputHandler(CompletionSnippetSession session) : TextAreaStackedInputHandler(session._textArea)
	{
		/// <inheritdoc/>
		public override void Detach()
		{
			base.Detach();
			session.End();
		}

		/// <inheritdoc/>
		public override void OnPreviewKeyDown(KeyEventArgs e)
		{
			switch (e.Key)
			{
				case Key.Tab when IsShiftOrNothing(e):
					session.Move(isForward: !IsShift(e));
					e.Handled = true;
					break;

				case Key.Return:
					session.Finish();
					e.Handled = true;
					break;

				case Key.Escape:
					session.End();
					e.Handled = true;
					break;
			}
		}

		private static bool IsShift(KeyEventArgs e) =>
#if AVALONIA
			e.KeyModifiers == KeyModifiers.Shift;
#else
			e.KeyboardDevice.Modifiers == ModifierKeys.Shift;
#endif

		private static bool IsShiftOrNothing(KeyEventArgs e) =>
#if AVALONIA
			e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift;
#else
			e.KeyboardDevice.Modifiers is ModifierKeys.None or ModifierKeys.Shift;
#endif
	}
}
