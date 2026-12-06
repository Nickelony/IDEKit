using System.ComponentModel;

namespace Nickelony.Toolkit.Dialogs;

/// <summary>Maps a view model to the window that shows its view, so a dialog that the view model opens belongs to it.</summary>
/// <typeparam name="TOwner">The type of the window or top level of the UI framework.</typeparam>
/// <remarks>
/// The service asks the resolver for the owner of each dialog and picker it shows. The resolver of a host that keeps the
/// views of its view models in a place the standard resolver does not search, such as a window it creates itself, implements
/// this contract.
/// Members added after 1.0 arrive as default interface members, so a resolver that the host wrote keeps compiling.
/// </remarks>
public interface IDialogOwnerResolver<TOwner>
	where TOwner : class
{
	/// <summary>Resolves the window that shows the view of a view model.</summary>
	/// <param name="viewModel">The view model that opens a dialog.</param>
	/// <returns>The window, or <see langword="null"/> when no window shows the view model, so the service uses the active window.</returns>
	TOwner? Resolve(INotifyPropertyChanged viewModel);
}
