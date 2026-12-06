namespace Nickelony.Toolkit.Commands;

/// <summary>A catalog that tells its subscribers when the commands it lists change.</summary>
/// <remarks>
/// A surface that lists the commands rebuilds when <see cref="CommandsChanged"/> is raised.
/// The catalog raises it after <see cref="ICommandCatalog.Descriptors"/> holds the new list, on the thread
/// that changed the list, so a host whose surface lives on a UI thread changes its catalog there or marshals the call.
/// <see cref="MutableCommandCatalog"/> is the implementation.
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </remarks>
public interface INotifyingCommandCatalog : ICommandCatalog
{
	/// <summary>
	/// Raised after a command joined the catalog, left it or was replaced, with the ids of the commands that changed.
	/// </summary>
	event EventHandler<CommandsChangedEventArgs>? CommandsChanged;
}
