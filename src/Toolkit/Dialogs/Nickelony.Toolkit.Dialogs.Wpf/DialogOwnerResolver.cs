using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Nickelony.Toolkit.Dialogs.Wpf;

/// <summary>
/// Resolves the window that shows a view model by searching the visual tree of each window of the application for an element whose
/// data context is the view model.
/// </summary>
/// <remarks>
/// <para>
/// A view model that a window holds as its own data context, or that a view inside the window holds, such as a docked
/// panel, is found, and so is the view model of a dialog that is shown in a window or as an overlay. The search covers every
/// window of <see cref="Application.Windows"/> in the order WPF lists them, and it returns the first match.
/// </para>
/// <para>
/// A view model that no visual tree holds as a data context gets no owner, so the service uses the active window.
/// </para>
/// <para>
/// A <see cref="DialogWindowOwner"/> that a host passes as the owner resolves to its window, with no search.
/// </para>
/// </remarks>
public sealed class DialogOwnerResolver : IDialogOwnerResolver<Window>
{
	private readonly Func<IEnumerable<Window>> _getWindows;

	/// <summary>Creates a resolver that searches the windows of the application.</summary>
	public DialogOwnerResolver()
		: this(ApplicationWindows) { }

	internal DialogOwnerResolver(Func<IEnumerable<Window>> getWindows) => _getWindows = getWindows;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="viewModel"/> is <see langword="null"/>.</exception>
	public Window? Resolve(INotifyPropertyChanged viewModel)
	{
		ArgumentNullException.ThrowIfNull(viewModel);

		if (viewModel is DialogWindowOwner carrier)
			return carrier.Window;

		return Resolve(_getWindows(), viewModel);
	}

	/// <summary>Resolves the first of the windows that holds the view model as the data context of one of its elements.</summary>
	internal static Window? Resolve(IEnumerable<Window> windows, INotifyPropertyChanged viewModel) =>
		windows.FirstOrDefault(window => Holds(window, viewModel));

	private static IEnumerable<Window> ApplicationWindows() => Application.Current is { } application ? application.Windows.Cast<Window>() : [];

	private static bool Holds(DependencyObject element, INotifyPropertyChanged viewModel)
	{
		if (element is FrameworkElement { DataContext: { } context } && ReferenceEquals(context, viewModel))
			return true;

		if (element is not Visual && element is not Visual3D)
			return false;

		int count = VisualTreeHelper.GetChildrenCount(element);

		for (int index = 0; index < count; index++)
		{
			if (Holds(VisualTreeHelper.GetChild(element, index), viewModel))
				return true;
		}

		return false;
	}
}
