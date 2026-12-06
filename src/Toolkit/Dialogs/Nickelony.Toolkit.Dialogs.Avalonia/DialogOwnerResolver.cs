using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.Dialogs.Avalonia;

/// <summary>
/// Resolves the window or top level that shows a view model by searching the visual tree of each window of the application for
/// an element whose data context is the view model.
/// </summary>
/// <remarks>
/// <para>
/// A view model that a window holds as its own data context, or that a view inside the window holds, such as a docked
/// panel, is found, and so is the view model of a dialog that is shown in a window or as an overlay. The search covers the
/// windows of a desktop lifetime, or the top level of the main view of a single-view lifetime, and it returns the first match.
/// </para>
/// <para>
/// A view model that no visual tree holds as a data context gets no owner, so the service uses the active window.
/// </para>
/// <para>
/// A <see cref="DialogWindowOwner"/> that a host passes as the owner resolves to its window or top level, with no search.
/// </para>
/// </remarks>
public sealed class DialogOwnerResolver : IDialogOwnerResolver<TopLevel>
{
	private readonly Func<IEnumerable<TopLevel>> _getTopLevels;

	/// <summary>Creates a resolver that searches the windows or the top level of the application.</summary>
	public DialogOwnerResolver()
		: this(TopLevels) { }

	internal DialogOwnerResolver(Func<IEnumerable<TopLevel>> getTopLevels) => _getTopLevels = getTopLevels;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="viewModel"/> is <see langword="null"/>.</exception>
	public TopLevel? Resolve(INotifyPropertyChanged viewModel)
	{
		ArgumentNullException.ThrowIfNull(viewModel);

		if (viewModel is DialogWindowOwner carrier)
			return carrier.Window;

		return Resolve(_getTopLevels(), viewModel);
	}

	/// <summary>Resolves the first of the top levels that holds the view model as the data context of one of its elements.</summary>
	internal static TopLevel? Resolve(IEnumerable<TopLevel> topLevels, INotifyPropertyChanged viewModel) =>
		topLevels.FirstOrDefault(topLevel => Holds(topLevel, viewModel));

	private static IEnumerable<TopLevel> TopLevels()
	{
		switch (Application.Current?.ApplicationLifetime)
		{
			case IClassicDesktopStyleApplicationLifetime desktop:
				return desktop.Windows;

			case ISingleViewApplicationLifetime { MainView: { } view } when TopLevel.GetTopLevel(view) is { } topLevel:
				return [topLevel];

			default:
				return [];
		}
	}

	private static bool Holds(Visual element, INotifyPropertyChanged viewModel)
	{
		if (element is StyledElement { DataContext: { } context } && ReferenceEquals(context, viewModel))
			return true;

		foreach (Visual child in element.GetVisualChildren())
		{
			if (Holds(child, viewModel))
				return true;
		}

		return false;
	}
}
