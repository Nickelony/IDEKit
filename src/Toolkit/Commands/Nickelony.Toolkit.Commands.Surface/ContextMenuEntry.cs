namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>One item a host asks for in a context menu: a command, a separator or a submenu.</summary>
/// <remarks>
/// A command id converts
/// to an entry implicitly, so a list reads <c>["edit.cut", "edit.copy", ContextMenuEntry.Separator, "edit.paste"]</c>.
/// <see cref="CommandSurface.CreateContextMenu"/> turns the list into menu entries and drops a separator
/// that comes first, last or twice in a row, so a host that leaves out some commands for the state it is in needs
/// no bookkeeping for the separators between them.
/// </remarks>
public sealed class ContextMenuEntry
{
	private ContextMenuEntry(string? commandId, string? title, char? accessKey, IReadOnlyList<ContextMenuEntry>? entries)
	{
		CommandId = commandId;
		Title = title;
		AccessKey = accessKey;
		Entries = entries;
	}

	/// <summary>A line between two groups of entries.</summary>
	public static ContextMenuEntry Separator { get; } = new(commandId: null, title: null, accessKey: null, entries: null);

	/// <summary>Converts the id of a command to the entry that lists it.</summary>
	/// <param name="commandId">The id of a command of the catalog, or a former id of it.</param>
	/// <returns>The entry.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	public static implicit operator ContextMenuEntry(string commandId) => ForCommand(commandId);

	/// <summary>Creates the entry that lists a command.</summary>
	/// <param name="commandId">The id of a command of the catalog, or a former id of it.</param>
	/// <returns>The entry.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	public static ContextMenuEntry ForCommand(string commandId)
	{
		ArgumentNullException.ThrowIfNull(commandId);
		return new ContextMenuEntry(commandId, title: null, accessKey: null, entries: null);
	}

	/// <summary>Creates the entry that holds a submenu.</summary>
	/// <param name="title">The plain text of the submenu header, which the host translates itself.</param>
	/// <param name="entries">The entries of the submenu.</param>
	/// <param name="accessKey">
	/// A letter or a digit of <paramref name="title"/> that the header marks as its access key,
	/// or <see langword="null"/> for none.
	/// </param>
	/// <returns>The entry.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="title"/> or <paramref name="entries"/> is <see langword="null"/>.
	/// </exception>
	public static ContextMenuEntry ForSubmenu(string title, IReadOnlyList<ContextMenuEntry> entries, char? accessKey = null)
	{
		ArgumentNullException.ThrowIfNull(title);
		ArgumentNullException.ThrowIfNull(entries);

		return new ContextMenuEntry(commandId: null, title, accessKey, entries: [.. entries]);
	}

	internal string? CommandId { get; }

	internal string? Title { get; }

	internal char? AccessKey { get; }

	internal IReadOnlyList<ContextMenuEntry>? Entries { get; }
}
