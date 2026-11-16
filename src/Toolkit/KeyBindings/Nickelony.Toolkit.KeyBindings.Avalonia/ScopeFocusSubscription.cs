using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>
/// Calls an action when the focus leaves an element, its window is deactivated, or it leaves the visual tree.
/// </summary>
/// <remarks>
/// Focus that moves between two elements inside the scope does not call the action,
/// because a key pressed after such a move still belongs to the scope. A popup of the scope, such as a context
/// menu or a flyout, counts as inside only when the caller asks for it, because a key release that goes to a popup
/// never reaches the scope. The subscription is not thread-safe: it observes input events and must be created,
/// used and disposed on the UI thread.
/// </remarks>
internal sealed class ScopeFocusSubscription : IDisposable
{
	private readonly InputElement _scope;
	private readonly Action _onLeft;
	private readonly bool _countsPopupsAsInside;

	private Window? _window;
	private bool _isDisposed;

	internal ScopeFocusSubscription(InputElement scope, Action onLeft, bool countsPopupsAsInside)
	{
		_scope = scope;
		_onLeft = onLeft;
		_countsPopupsAsInside = countsPopupsAsInside;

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

	// The visual tree of a popup ends at its host, which reaches the Popup only through the logical tree. A context menu or a flyout
	// reaches the element it belongs to only through its placement target.

	// A walk that stopped at the visual root would take a menu item of the scope for a stranger. The walk ends at a window, whose
	// logical parent leads back into its own visual tree.
	private static StyledElement? ParentOf(StyledElement node)
	{
		if (node.Parent is Popup owner)
			return owner;

		if (node is PopupRoot)
			return node.Parent;

		if (node is TopLevel)
			return null;

		StyledElement? parent = (node as Visual)?.GetVisualParent() as StyledElement ?? node.Parent;
		return parent ?? (node as Popup)?.PlacementTarget;
	}

	private void HandleLostFocus(object? sender, RoutedEventArgs e)
	{
		IInputElement? focused = TopLevel.GetTopLevel(_scope)?.FocusManager?.GetFocusedElement();

		for (var node = focused as StyledElement; node is not null; node = ParentOf(node))
		{
			if (ReferenceEquals(node, _scope))
				return;

			if (!_countsPopupsAsInside && (node is PopupRoot || node.Parent is Popup))
				break;
		}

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
