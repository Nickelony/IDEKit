using System.Windows;
using System.Windows.Threading;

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

	/// <summary>Runs an action on the thread of an element: at once when the caller is that thread, and later on it otherwise.</summary>
	internal static void RunOnUiThread(DependencyObject element, Action action)
	{
		if (element.Dispatcher.CheckAccess())
			action();
		else
			_ = element.Dispatcher.BeginInvoke(DispatcherPriority.Normal, action);
	}
}
