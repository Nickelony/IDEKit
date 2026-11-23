using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

internal sealed partial class CompletionPopupSession
{
	private WindowBase? _owner;
	private IDisposable? _pointerPress;

	/// <summary>Whether the session holds a subscription to the presses of the text area, which a test reads after a close.</summary>
	internal bool IsListeningToPresses => _pointerPress is not null;

	private partial void SubscribeToEngine()
	{
		_owner = PopupSeam.OwningWindow(_textArea);

		_textArea.LostFocus += HandleLostFocus;
		_textArea.PointerWheelChanged += HandlePointerWheelChanged;
		_textArea.DetachedFromVisualTree += HandleDetached;
		_textArea.TextView.ScrollOffsetChanged += HandleScrolled;

		// A press in the editor ends the completion, as a click that moves the caret does; a press in the list never reaches the text area.
		_pointerPress = PopupSeam.SubscribePointerPress(_textArea, _popup.Close);

		if (_owner is not null)
		{
			_owner.Deactivated += HandleOwnerDeactivated;
			_owner.Resized += HandleOwnerResized;
			_owner.PropertyChanged += HandleOwnerPropertyChanged;
		}
	}

	private partial void UnsubscribeFromEngine()
	{
		_textArea.LostFocus -= HandleLostFocus;
		_textArea.PointerWheelChanged -= HandlePointerWheelChanged;
		_textArea.DetachedFromVisualTree -= HandleDetached;
		_textArea.TextView.ScrollOffsetChanged -= HandleScrolled;

		_pointerPress?.Dispose();
		_pointerPress = null;

		if (_owner is not null)
		{
			_owner.Deactivated -= HandleOwnerDeactivated;
			_owner.Resized -= HandleOwnerResized;
			_owner.PropertyChanged -= HandleOwnerPropertyChanged;
		}
	}

	private bool IsTextAreaFocused() => !PopupSeam.IsWindowInactive(_textArea) && _textArea.IsFocused;

	private void HandleDetached(object? sender, VisualTreeAttachmentEventArgs e) => _popup.Close();

	private void HandleLostFocus(object? sender, RoutedEventArgs e) => PostFocusCheck();

	private void HandleOwnerDeactivated(object? sender, EventArgs e) => PostFocusCheck();

	// An owner that is minimized is deactivated first, and the popup that the owner hosts would stay on screen over the desktop.
	private void HandleOwnerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
	{
		if (e.Property == Window.WindowStateProperty && e.NewValue is WindowState.Minimized)
			_popup.Close();
	}

	// The text view shows another area once the window has its new size, so the line of the popup is checked after the layout.
	private void HandleOwnerResized(object? sender, WindowResizedEventArgs e) =>
		_textArea.Dispatcher.Post(_popup.FollowStart, DispatcherPriority.Background);

	private void HandleScrolled(object? sender, EventArgs e) => _popup.FollowStart();

	// The wheel over the editor scrolls the list instead, as the list is what the user is working with.
	private void HandlePointerWheelChanged(object? sender, PointerWheelEventArgs e)
	{
		Control scrolled = (Control?)_popup.CompletionList.ScrollViewer ?? _popup.CompletionList.ListBox;

		var forwarded = new PointerWheelEventArgs(
			source: scrolled,
			pointer: e.Pointer,
			rootVisual: scrolled,
			rootVisualPosition: e.GetPosition(scrolled),
			timestamp: e.Timestamp,
			properties: e.GetCurrentPoint(scrolled).Properties,
			modifiers: e.KeyModifiers,
			delta: e.Delta
		)
		{
			RoutedEvent = InputElement.PointerWheelChangedEvent,
		};

		scrolled.RaiseEvent(forwarded);

		e.Handled = forwarded.Handled;
	}

	private void PostFocusCheck() => _textArea.Dispatcher.Post(CloseIfFocusLost, DispatcherPriority.Background);
}
