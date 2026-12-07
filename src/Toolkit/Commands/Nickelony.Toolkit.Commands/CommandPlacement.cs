namespace Nickelony.Toolkit.Commands;

/// <summary>Says which menu or toolbar lists a command, whether a separator comes before it, and where it stands among the others.</summary>
/// <remarks>
/// <see cref="CommandDescriptor.WithMenuPlacement"/> and <see cref="CommandDescriptor.WithToolbarPlacement"/>
/// create it.
/// </remarks>
public sealed class CommandPlacement
{
	internal CommandPlacement(string container, bool beginsGroup, bool isPath, int order = 0)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(container);

		if (isPath && container.Split('/').Any(string.IsNullOrWhiteSpace))
			throw new ArgumentException("A menu path holds names separated by '/', and no name is empty.", nameof(container));

		if (!isPath && container.Contains('/', StringComparison.Ordinal))
			throw new ArgumentException("A toolbar name is one name, not a path.", nameof(container));

		Container = container;
		BeginsGroup = beginsGroup;
		Order = order;
	}

	/// <summary>The menu path, whose names a slash separates, or the name of the toolbar.</summary>
	public string Container { get; }

	/// <summary>
	/// Whether a separator comes before the command, unless it is the first one of its container. When it is the first item of
	/// a submenu, at any depth, the separator comes before the outermost submenu that it opens, unless that submenu is first.
	/// </summary>
	public bool BeginsGroup { get; }

	/// <summary>
	/// Where a menu or a toolbar puts the command among its items, lowest first; <c>0</c> unless
	/// <see cref="CommandDescriptor.WithMenuPlacement"/> or <see cref="CommandDescriptor.WithToolbarPlacement"/> was given another.
	/// </summary>
	/// <remarks>
	/// Commands with the same order keep the order of the catalog, so a menu or a toolbar of commands that set none follows the
	/// catalog. A submenu stands where the lowest order of the commands it holds, at any depth, puts it, and the top-level menus
	/// stand by the same rule.
	/// </remarks>
	public int Order { get; }
}
