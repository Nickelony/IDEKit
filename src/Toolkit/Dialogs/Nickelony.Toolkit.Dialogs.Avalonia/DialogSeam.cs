using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Templates;
using Avalonia.Threading;

namespace Nickelony.Toolkit.Dialogs.Avalonia;

/// <summary>The calls of the shared source that name the Avalonia types of a view, the application and the dispatcher.</summary>
internal static class DialogSeam
{
	/// <summary>Sets the view model as the data context of a view, unless the view is the view model itself.</summary>
	internal static void SetDataContext(object view, object viewModel)
	{
		if (!ReferenceEquals(view, viewModel) && view is StyledElement element)
			element.DataContext = viewModel;
	}

	/// <summary>Whether the application defines a data template that matches the type.</summary>
	/// <remarks>
	/// A template that matches by the content of its data, rather than by type, is not found here, because the check has no
	/// instance of the view model; such a view model registers a view with the locator.
	/// </remarks>
	internal static bool HasDataTemplate(Type viewModelType)
	{
		if (Application.Current is not { } application)
			return false;

		foreach (var template in application.DataTemplates)
		{
			if (template is DataTemplate { DataType: { } dataType } && dataType.IsAssignableFrom(viewModelType))
				return true;
		}

		return false;
	}

	/// <summary>Brings the window that holds the root forward, and restores it when it is minimized.</summary>
	internal static void Activate(object root)
	{
		if (root is not Visual visual || TopLevel.GetTopLevel(visual) is not Window window)
			return;

		if (window.WindowState == WindowState.Minimized)
			window.WindowState = WindowState.Normal;

		window.Activate();
	}

	/// <summary>Runs an action on the thread of the UI: at once when the caller is that thread, and later on it otherwise.</summary>
	internal static void RunOnUiThread(StyledElement element, Action action)
	{
		if (Dispatcher.UIThread.CheckAccess())
			action();
		else
			Dispatcher.UIThread.Post(action);
	}
}
