using System.ComponentModel;

#if AVALONIA
using DialogOwner = Avalonia.Controls.TopLevel;

namespace Nickelony.Toolkit.Dialogs.Avalonia;

#else
using DialogOwner = System.Windows.Window;

namespace Nickelony.Toolkit.Dialogs.Wpf;

#endif // AVALONIA

/// <summary>
/// Names a window as the owner of a call of <see cref="IDialogService"/>, for a host whose owner is a window with no view
/// model behind it.
/// </summary>
/// <remarks>
/// <para>
/// A call takes the view model that opens the dialog as its owner and finds the window that shows it. A host that has the
/// window and no such view model, such as a WPF window that a Windows Forms application opens, whose content has no view model, passes a carrier in its place, and the
/// <see cref="DialogOwnerResolver"/> answers the window of the carrier without a search. A resolver that a host writes
/// recognizes the carrier itself.
/// </para>
/// <para>
/// The service tells owners by reference, so a host keeps one carrier for a window and passes it to every call and to
/// <see cref="IDialogService.CloseAll"/>. The carrier never raises <see cref="INotifyPropertyChanged.PropertyChanged"/>.
/// </para>
/// </remarks>
public sealed class DialogWindowOwner : INotifyPropertyChanged
{
	/// <summary>Creates a carrier for a window.</summary>
	/// <param name="window">The window that owns the dialogs of a call; in Avalonia, the window or top level.</param>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	public DialogWindowOwner(DialogOwner window)
	{
		ArgumentNullException.ThrowIfNull(window);

		Window = window;
	}

	event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
	{
		add { }
		remove { }
	}

	/// <summary>The window that owns the dialogs of a call; in Avalonia, the window or top level.</summary>
	public DialogOwner Window { get; }
}
