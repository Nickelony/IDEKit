using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

internal sealed partial class CompletionPopupSession
{
	private Window? _owner;
	private IDisposable? _pointerPress;

	/// <summary>Whether the session holds a subscription to the presses of the text area, which a test reads after a close.</summary>
	internal bool IsListeningToPresses => _pointerPress is not null;

	private partial void SubscribeToEngine()
	{
		_owner = Window.GetWindow(_textArea);

		_textArea.LostKeyboardFocus += HandleLostKeyboardFocus;
		_textArea.MouseWheel += HandleMouseWheel;
		_textArea.Unloaded += HandleUnloaded;
		_textArea.TextView.ScrollOffsetChanged += HandleScrolled;

		// A press in the editor ends the completion, as a click that moves the caret does; a press in the list never reaches the text area.
		_pointerPress = PopupSeam.SubscribePointerPress(_textArea, _popup.Close);

		if (_owner is not null)
		{
			_owner.Deactivated += HandleOwnerDeactivated;
			_owner.LocationChanged += HandleOwnerMoved;
			_owner.SizeChanged += HandleOwnerResized;
			_owner.StateChanged += HandleOwnerStateChanged;
		}
	}

	private partial void UnsubscribeFromEngine()
	{
		_textArea.LostKeyboardFocus -= HandleLostKeyboardFocus;
		_textArea.MouseWheel -= HandleMouseWheel;
		_textArea.Unloaded -= HandleUnloaded;
		_textArea.TextView.ScrollOffsetChanged -= HandleScrolled;

		_pointerPress?.Dispose();
		_pointerPress = null;

		if (_owner is not null)
		{
			_owner.Deactivated -= HandleOwnerDeactivated;
			_owner.LocationChanged -= HandleOwnerMoved;
			_owner.SizeChanged -= HandleOwnerResized;
			_owner.StateChanged -= HandleOwnerStateChanged;
		}
	}

	private bool IsTextAreaFocused() => (_owner is null || _owner.IsActive) && _textArea.IsKeyboardFocused;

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
}
