using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Nickelony.Toolkit.Modal.Wpf;

namespace Nickelony.Toolkit.Dialogs.Wpf;

/// <summary>The calls of the shared source that name the WPF types of a view, the application and the dispatcher.</summary>
internal static class DialogSeam
{
	/// <summary>Sets the view model as the data context of a view, unless the view is the view model itself.</summary>
	internal static void SetDataContext(object view, object viewModel)
	{
		if (!ReferenceEquals(view, viewModel) && view is FrameworkElement element)
			element.DataContext = viewModel;
	}

	/// <summary>Whether the view is a window, which owns a surface of its own and so cannot be the content of a dialog.</summary>
	internal static bool IsWindow(object view) => view is Window;

	/// <summary>Whether the application defines a data template for the type or for one of its base types.</summary>
	internal static bool HasDataTemplate(Type viewModelType)
	{
		if (Application.Current is not { } application)
			return false;

		for (Type? type = viewModelType; type is not null; type = type.BaseType)
		{
			if (application.TryFindResource(new DataTemplateKey(type)) is DataTemplate)
				return true;
		}

		return false;
	}

	/// <summary>Brings the window that holds the root forward, and restores it when it is minimized.</summary>
	internal static void Activate(object root)
	{
		if (root is not DependencyObject element || Window.GetWindow(element) is not { } window)
			return;

		if (window.WindowState == WindowState.Minimized)
			window.WindowState = WindowState.Normal;

		_ = window.Activate();
	}

	/// <summary>
	/// Sets the title of the window or the caption of the overlay that shows the root, and leaves the title of the owner
	/// window alone when the root is no content of a window of its own.
	/// </summary>
	internal static void SetTitle(object root, string? title)
	{
		if (root is not DependencyObject element)
			return;

		for (DependencyObject? ancestor = element; ancestor is not null; ancestor = VisualTreeHelper.GetParent(ancestor))
		{
			if (ancestor is ModalOverlay overlay && ReferenceEquals(overlay.Content, root))
			{
				overlay.Caption = title;

				return;
			}
		}

		if (Window.GetWindow(element) is { } window && ReferenceEquals(window.Content, root))
			window.Title = title ?? string.Empty;
	}

	/// <summary>Runs an action on the thread of the root: at once when the caller is that thread, and later on it otherwise.</summary>
	internal static void RunOnUiThread(object root, Action action)
	{
		Dispatcher? dispatcher = root is DispatcherObject element ? element.Dispatcher : Application.Current?.Dispatcher;

		if (dispatcher is null || dispatcher.CheckAccess())
			action();
		else
			_ = dispatcher.BeginInvoke(DispatcherPriority.Normal, action);
	}
}
