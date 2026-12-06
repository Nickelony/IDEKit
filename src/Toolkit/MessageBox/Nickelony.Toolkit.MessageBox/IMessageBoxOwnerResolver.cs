namespace Nickelony.Toolkit.MessageBox;

/// <summary>Names the window that owns the next message box of a <see cref="IMessageBoxService"/>.</summary>
/// <typeparam name="TOwner">The type of the window or top level of the UI framework.</typeparam>
/// <remarks>
/// A service call names no owner, so the service asks the resolver for it each time it shows a box. A host with a main
/// window, or with one window for each project of a studio, implements this contract and returns the window that is
/// current then.
/// </remarks>
public interface IMessageBoxOwnerResolver<TOwner>
	where TOwner : class
{
	/// <summary>Resolves the window that owns the next message box.</summary>
	/// <returns>
	/// The window, or <see langword="null"/> when the host has none, so the box belongs to the active window, and without
	/// one the main window.
	/// </returns>
	TOwner? Resolve();
}
