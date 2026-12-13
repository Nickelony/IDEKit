using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

internal sealed partial class CompletionPopupSession
{
	private Window? _owner;
	private UIElement? _root;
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

		// The wheel over the tooltip never reaches the tooltip, whose window the platform makes transparent to the pointer: the window below gets it, so the
		// wheel is read at the root of the editor, which every wheel turn of the window tunnels through first.
		_root = (PresentationSource.FromVisual(_textArea) as HwndSource)?.RootVisual as UIElement;
		_root?.AddHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(HandleRootMouseWheel));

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

		_root?.RemoveHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(HandleRootMouseWheel));
		_root = null;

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
	private void HandleMouseWheel(object sender, MouseWheelEventArgs e) => e.Handled = Forward(e, (UIElement?)_popup.CompletionList.ScrollViewer ?? _popup.CompletionList.ListBox);

	// The wheel over the tooltip scrolls its documentation, as it would if the platform let the pointer reach the tooltip. The tooltip takes the wheel
	// whether or not the documentation scrolls, so the text view behind it does not scroll under the pointer.
	private void HandleRootMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (e.Handled || !_popup.IsTooltipOpen || _popup.Tooltip.Content is not UIElement documentation || !PopupWindowInterop.IsPointerOverWindowOf(_popup.Tooltip, _popup.Cursor.GetPosition))
			return;

		_ = Forward(e, documentation);

		e.Handled = true;
	}

	// Raises the wheel turn on an element in the two stages of a routed event, and tells whether the element took it.
	private static bool Forward(MouseWheelEventArgs e, UIElement target)
	{
		var forwarded = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent };

		target.RaiseEvent(forwarded);

		forwarded.RoutedEvent = UIElement.MouseWheelEvent;
		target.RaiseEvent(forwarded);

		return forwarded.Handled;
	}

	private void PostFocusCheck() => _ = _textArea.Dispatcher.InvokeAsync(CloseIfFocusLost, DispatcherPriority.Background);
}
