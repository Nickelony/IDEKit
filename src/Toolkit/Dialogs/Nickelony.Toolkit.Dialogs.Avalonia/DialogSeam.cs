using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Templates;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nickelony.Toolkit.Modal.Avalonia;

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

	/// <summary>Whether the view is a window or another top level, which owns a surface of its own and so cannot be the content of a dialog.</summary>
	internal static bool IsWindow(object view) => view is TopLevel;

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

	/// <summary>
	/// Sets the title of the window or the caption of the overlay that shows the root, and leaves the title of the owner
	/// window alone when the root is no content of a window of its own.
	/// </summary>
	internal static void SetTitle(object root, string? title)
	{
		if (root is not Visual visual)
			return;

		foreach (Visual ancestor in visual.GetSelfAndVisualAncestors())
		{
			if (ancestor is ModalOverlay overlay && ReferenceEquals(overlay.Content, root))
			{
				overlay.Caption = title;

				return;
			}
		}

		if (TopLevel.GetTopLevel(visual) is Window window && ReferenceEquals(window.Content, root))
			window.Title = title ?? string.Empty;
	}

	/// <summary>Runs an action on the thread of the UI: at once when the caller is that thread, and later on it otherwise.</summary>
	internal static void RunOnUiThread(object root, Action action)
	{
		if (Dispatcher.UIThread.CheckAccess())
			action();
		else
			Dispatcher.UIThread.Post(action);
	}
}
