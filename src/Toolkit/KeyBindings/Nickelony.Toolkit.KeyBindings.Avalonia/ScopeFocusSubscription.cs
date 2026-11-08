using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>Calls an action when the focus leaves an element, its window is deactivated, or it leaves the visual tree.</summary>
/// <remarks>
/// Focus that moves between two elements inside the scope does not call the action, because a key pressed after such a move still belongs
/// to the scope. The subscription is not thread-safe: it observes input events and must be created, used and disposed on the UI thread.
/// </remarks>
internal sealed class ScopeFocusSubscription : IDisposable
{
	private readonly InputElement _scope;
	private readonly Action _onLeft;

	private Window? _window;
	private bool _isDisposed;

	internal ScopeFocusSubscription(InputElement scope, Action onLeft)
	{
		_scope = scope;
		_onLeft = onLeft;

		_scope.AddHandler(
			routedEvent: InputElement.LostFocusEvent,
			handler: HandleLostFocus,
			routes: RoutingStrategies.Bubble,
			handledEventsToo: true
		);

		_scope.AttachedToVisualTree += HandleScopeAttachedToVisualTree;
		_scope.DetachedFromVisualTree += HandleScopeDetachedFromVisualTree;

		ObserveWindow(TopLevel.GetTopLevel(_scope) as Window);
	}

	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_scope.RemoveHandler(InputElement.LostFocusEvent, HandleLostFocus);

		_scope.AttachedToVisualTree -= HandleScopeAttachedToVisualTree;
		_scope.DetachedFromVisualTree -= HandleScopeDetachedFromVisualTree;

		ObserveWindow(null);
	}

	private void HandleLostFocus(object? sender, RoutedEventArgs e)
	{
		IInputElement? focused = TopLevel.GetTopLevel(_scope)?.FocusManager?.GetFocusedElement();

		if (focused is Visual visual && (ReferenceEquals(visual, _scope) || _scope.IsVisualAncestorOf(visual)))
			return;

		_onLeft();
	}

	private void HandleScopeAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e) =>
		ObserveWindow(TopLevel.GetTopLevel(_scope) as Window);

	private void HandleScopeDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
	{
		ObserveWindow(null);
		_onLeft();
	}

	private void HandleWindowDeactivated(object? sender, EventArgs e) => _onLeft();

	private void ObserveWindow(Window? window)
	{
		if (ReferenceEquals(_window, window))
			return;

		if (_window is not null)
			_window.Deactivated -= HandleWindowDeactivated;

		_window = window;

		if (_window is not null)
			_window.Deactivated += HandleWindowDeactivated;
	}
}
