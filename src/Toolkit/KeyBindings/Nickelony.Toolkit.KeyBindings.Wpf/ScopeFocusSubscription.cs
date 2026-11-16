using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

/// <summary>
/// Calls an action when the keyboard focus leaves an element, its window is deactivated, or it is unloaded.
/// </summary>
/// <remarks>
/// Focus that moves between two elements inside the scope does not call the action, because a key
/// pressed after such a move still belongs to the scope. The subscription is not thread-safe: it observes input events
/// and must be created, used and disposed on the UI thread.
/// </remarks>
internal sealed class ScopeFocusSubscription : IDisposable
{
	private readonly FrameworkElement _scope;
	private readonly Action _onLeft;

	private Window? _window;
	private bool _isDisposed;

	internal ScopeFocusSubscription(FrameworkElement scope, Action onLeft)
	{
		_scope = scope;
		_onLeft = onLeft;

		_scope.AddHandler(Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(HandleLostKeyboardFocus), handledEventsToo: true);

		_scope.Loaded += HandleScopeLoaded;
		_scope.Unloaded += HandleScopeUnloaded;

		ObserveWindow(Window.GetWindow(_scope));
	}

	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_scope.RemoveHandler(Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(HandleLostKeyboardFocus));

		_scope.Loaded -= HandleScopeLoaded;
		_scope.Unloaded -= HandleScopeUnloaded;

		ObserveWindow(null);
	}

	// The visual tree of a popup ends at its PopupRoot, which reaches the Popup only through the logical tree, and a context menu or a tooltip
	// reaches the element it belongs to only through its placement target. A walk that stopped at the visual root would take a menu item of the
	// scope for a stranger.
	private static DependencyObject? ParentOf(DependencyObject node)
	{
		return node switch
		{
			ContentElement content => ContentOperations.GetParent(content) ?? LogicalTreeHelper.GetParent(content),
			ContextMenu { PlacementTarget: { } target } => target,
			Popup popup => VisualTreeHelper.GetParent(popup) ?? LogicalTreeHelper.GetParent(popup) ?? popup.PlacementTarget,
			Visual or System.Windows.Media.Media3D.Visual3D => VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node),
			_ => LogicalTreeHelper.GetParent(node),
		};
	}

	private void HandleLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		for (var node = e.NewFocus as DependencyObject; node is not null; node = ParentOf(node))
		{
			if (ReferenceEquals(node, _scope))
				return;
		}

		_onLeft();
	}

	private void HandleScopeLoaded(object sender, RoutedEventArgs e) => ObserveWindow(Window.GetWindow(_scope));

	private void HandleScopeUnloaded(object sender, RoutedEventArgs e)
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
