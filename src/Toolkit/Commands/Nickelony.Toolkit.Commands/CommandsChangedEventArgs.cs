namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Carries the ids of the commands that joined a catalog, left it or were replaced to the subscribers
/// of <see cref="INotifyingCommandCatalog.CommandsChanged"/>.
/// </summary>
/// <remarks>
/// A subscriber that cannot use the ids, such as a menu that rebuilds in full, ignores them. An id is the current id
/// of the command and never a former id, and no id is in two of the lists.
/// </remarks>
public sealed class CommandsChangedEventArgs : EventArgs
{
	/// <param name="addedIds">The ids of the commands that joined the catalog. The event args copy the list.</param>
	/// <param name="removedIds">The ids of the commands that left the catalog. The event args copy the list.</param>
	/// <param name="replacedIds">
	/// The ids of the commands that stayed under their id and became another descriptor. The event args copy the list.
	/// </param>
	/// <param name="contributor">
	/// The contributor that caused the change, or <see langword="null"/> when no contributor did.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="addedIds"/>, <paramref name="removedIds"/> or <paramref name="replacedIds"/>
	/// is <see langword="null"/>.
	/// </exception>
	public CommandsChangedEventArgs(
		IReadOnlyList<string> addedIds,
		IReadOnlyList<string> removedIds,
		IReadOnlyList<string> replacedIds,
		string? contributor = null
	)
	{
		ArgumentNullException.ThrowIfNull(addedIds);
		ArgumentNullException.ThrowIfNull(removedIds);
		ArgumentNullException.ThrowIfNull(replacedIds);

		AddedIds = Array.AsReadOnly([.. addedIds]);
		RemovedIds = Array.AsReadOnly([.. removedIds]);
		ReplacedIds = Array.AsReadOnly([.. replacedIds]);
		Contributor = contributor;
	}

	/// <summary>The ids of the commands that joined the catalog, in the order the catalog lists them.</summary>
	public IReadOnlyList<string> AddedIds { get; }

	/// <summary>The ids of the commands that left the catalog.</summary>
	public IReadOnlyList<string> RemovedIds { get; }

	/// <summary>The ids of the commands that stayed under their id and became another descriptor.</summary>
	public IReadOnlyList<string> ReplacedIds { get; }

	/// <summary>The contributor that caused the change, or <see langword="null"/> when no contributor did.</summary>
	/// <remarks>
	/// The contributor is the string that was given to the catalog, such as the id of the plugin that registered
	/// the commands.
	/// </remarks>
	public string? Contributor { get; }
}
