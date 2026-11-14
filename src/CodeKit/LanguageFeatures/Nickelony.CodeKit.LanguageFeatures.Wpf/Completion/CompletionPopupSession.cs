using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

/// <summary>
/// Keeps a shown completion popup in step with its text area: it filters the list as the caret moves, follows the edits, and closes the popup.
/// </summary>
/// <remarks>
/// <para>
/// The session subscribes when the popup is shown and unsubscribes when it closes, and it closes the popup by the rules
/// the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#the-completion-popup">language-features guide</see>
/// lists. A rule that reads the state of the window runs after the pending input, so a focus change that the user's own click causes settles first.
/// </para>
/// <para>
/// The session is created and used on the thread of the text area.
/// </para>
/// </remarks>
internal sealed class CompletionPopupSession : IDisposable
{
	private readonly CompletionPopup _popup;
	private readonly TextArea _textArea;
	private readonly TextDocument? _document;
	private readonly Window? _owner;
	private readonly CompletionPopupInputHandler _inputHandler;

	private bool _isDisposed;

	/// <param name="popup">The popup that the session serves.</param>
	internal CompletionPopupSession(CompletionPopup popup)
	{
		_popup = popup;
		_textArea = popup.TextArea;
		_document = _textArea.Document;
		_owner = Window.GetWindow(_textArea);
		_inputHandler = new CompletionPopupInputHandler(popup);

		if (_document is not null)
			_document.Changing += HandleDocumentChanging;

		_textArea.Caret.PositionChanged += HandleCaretPositionChanged;
		_textArea.DocumentChanged += HandleDocumentReplaced;
		_textArea.LostKeyboardFocus += HandleLostKeyboardFocus;
		_textArea.MouseWheel += HandleMouseWheel;
		_textArea.Unloaded += HandleUnloaded;
		_textArea.TextView.ScrollOffsetChanged += HandleScrolled;

		if (_owner is not null)
		{
			_owner.Deactivated += HandleOwnerDeactivated;
			_owner.LocationChanged += HandleOwnerMoved;
			_owner.SizeChanged += HandleOwnerResized;
			_owner.StateChanged += HandleOwnerStateChanged;
		}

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
		_textArea.LostKeyboardFocus -= HandleLostKeyboardFocus;
		_textArea.MouseWheel -= HandleMouseWheel;
		_textArea.Unloaded -= HandleUnloaded;
		_textArea.TextView.ScrollOffsetChanged -= HandleScrolled;

		if (_owner is not null)
		{
			_owner.Deactivated -= HandleOwnerDeactivated;
			_owner.LocationChanged -= HandleOwnerMoved;
			_owner.SizeChanged -= HandleOwnerResized;
			_owner.StateChanged -= HandleOwnerStateChanged;
		}

		_textArea.PopStackedInputHandler(_inputHandler);
	}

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

	private void HandleUnloaded(object sender, RoutedEventArgs e) => _popup.Close();

	private void HandleLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => PostFocusCheck();

	private void HandleOwnerDeactivated(object? sender, EventArgs e) => PostFocusCheck();

	// An owner that is minimized is deactivated first, and the popup is a window of its own that would stay on screen over the desktop.
	private void HandleOwnerStateChanged(object? sender, EventArgs e)
	{
		if (_owner?.WindowState == WindowState.Minimized)
			_popup.Close();
	}

	// A popup does not follow its window, so the window's move makes the popup compute its position again.
	private void HandleOwnerMoved(object? sender, EventArgs e) => _popup.Reposition();

	// The text view shows another area once the window has its new size, so the line of the popup is checked after the layout.
	private void HandleOwnerResized(object sender, SizeChangedEventArgs e) =>
		_ = _textArea.Dispatcher.InvokeAsync(_popup.FollowStart, DispatcherPriority.Background);

	private void HandleScrolled(object? sender, EventArgs e) => _popup.FollowStart();

	// The wheel over the editor scrolls the list instead, as the list is what the user is working with.
	private void HandleMouseWheel(object sender, MouseWheelEventArgs e)
	{
		UIElement scrolled = (UIElement?)_popup.CompletionList.ScrollViewer ?? _popup.CompletionList.ListBox;

		var forwarded = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent };

		scrolled.RaiseEvent(forwarded);

		forwarded.RoutedEvent = UIElement.MouseWheelEvent;
		scrolled.RaiseEvent(forwarded);

		e.Handled = forwarded.Handled;
	}

	private void PostFocusCheck() => _ = _textArea.Dispatcher.InvokeAsync(CloseIfFocusLost, DispatcherPriority.Background);

	// The text area counts as focused only while its window is the active one, because a window that lost the activation keeps the logical focus.
	private void CloseIfFocusLost()
	{
		bool isTextAreaFocused = (_owner is null || _owner.IsActive) && _textArea.IsKeyboardFocused;

		if (!isTextAreaFocused)
			_popup.Close();
	}
}
