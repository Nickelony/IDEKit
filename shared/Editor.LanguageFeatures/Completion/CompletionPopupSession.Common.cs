#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>
/// Keeps a shown completion popup in step with its text area: it filters the list as the caret moves,
/// follows the edits, and closes the popup.
/// </summary>
/// <remarks>
/// <para>
/// The session
/// subscribes when the popup is shown and unsubscribes when it closes, and it closes the popup by the rules the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesCompletionPopupGuide.md#the-completion-popup">language-features completion popup</see>
/// lists. A rule that reads the state of the window runs after the pending input, so a focus change that the user's
/// own click causes settles first.
/// </para>
/// <para>
/// The session is created and used on the thread of the text area.
/// </para>
/// </remarks>
internal sealed partial class CompletionPopupSession : IDisposable
{
	private readonly CompletionPopup _popup;
	private readonly TextArea _textArea;
	private readonly TextDocument? _document;
	private readonly CompletionPopupInputHandler _inputHandler;

	private bool _isDisposed;

	/// <param name="popup">The popup that the session serves.</param>
	internal CompletionPopupSession(CompletionPopup popup)
	{
		_popup = popup;
		_textArea = popup.TextArea;
		_document = _textArea.Document;
		_inputHandler = new CompletionPopupInputHandler(popup);

		if (_document is not null)
			_document.Changing += HandleDocumentChanging;

		_textArea.Caret.PositionChanged += HandleCaretPositionChanged;
		_textArea.DocumentChanged += HandleDocumentReplaced;

		SubscribeToEngine();

		_textArea.PushStackedInputHandler(_inputHandler);
	}

	/// <summary>Removes every subscription and the input handler; a second call does nothing.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		if (_document is not null)
			_document.Changing -= HandleDocumentChanging;

		_textArea.Caret.PositionChanged -= HandleCaretPositionChanged;
		_textArea.DocumentChanged -= HandleDocumentReplaced;

		UnsubscribeFromEngine();

		_textArea.PopStackedInputHandler(_inputHandler);
	}

	/// <summary>
	/// Subscribes to the events of the text area, its window and its text view that differ by engine.
	/// </summary>
	private partial void SubscribeToEngine();

	/// <summary>Removes the subscriptions that <see cref="SubscribeToEngine"/> made.</summary>
	private partial void UnsubscribeFromEngine();

	// The range follows the edits, and a removal that ends where the range starts, such as the backspace after the character that opened
	// completion, ends the session.
	private void HandleDocumentChanging(object? sender, DocumentChangeEventArgs e)
	{
		if (e.RemovalLength > 0 && e.Offset + e.RemovalLength == _popup.StartOffset)
		{
			_popup.Close();
			return;
		}

		_popup.StartOffset = e.GetNewOffset(_popup.StartOffset, AnchorMovementType.BeforeInsertion);
		_popup.EndOffset = e.GetNewOffset(_popup.EndOffset, AnchorMovementType.AfterInsertion);
	}

	// A caret inside the range filters the list by the text before it, and a caret that leaves the range ends the session.
	private void HandleCaretPositionChanged(object? sender, EventArgs e)
	{
		int offset = _textArea.Caret.Offset;

		if (offset < _popup.StartOffset || offset > _popup.EndOffset)
		{
			_popup.Close();
			return;
		}

		string query =
			offset == _popup.StartOffset || _textArea.Document is not TextDocument document
				? string.Empty
				: document.GetText(_popup.StartOffset, offset - _popup.StartOffset);

		_popup.CompletionList.SelectItem(query);
	}

	private void HandleDocumentReplaced(object? sender, EventArgs e) => _popup.Close();

	// The text area counts as focused only while its window is the active one, because a window that lost the activation keeps the logical focus.
	private void CloseIfFocusLost()
	{
		if (!IsTextAreaFocused())
			_popup.Close();
	}
}
