namespace Nickelony.Toolkit.Commands;

/// <summary>Says which menu or toolbar lists a command and whether a separator comes before it.</summary>
/// <remarks>
/// <see cref="CommandDescriptor.WithMenuPlacement"/> and <see cref="CommandDescriptor.WithToolbarPlacement"/>
/// create it.
/// </remarks>
public sealed class CommandPlacement
{
	internal CommandPlacement(string container, bool beginsGroup, bool isPath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(container);

		if (isPath && container.Split('/').Any(string.IsNullOrWhiteSpace))
			throw new ArgumentException("A menu path holds names separated by '/', and no name is empty.", nameof(container));

		if (!isPath && container.Contains('/', StringComparison.Ordinal))
			throw new ArgumentException("A toolbar name is one name, not a path.", nameof(container));

		Container = container;
		BeginsGroup = beginsGroup;
	}

	/// <summary>The menu path, whose names a slash separates, or the name of the toolbar.</summary>
	public string Container { get; }

	/// <summary>Whether a separator comes before the command, unless it is the first one of its container.</summary>
	public bool BeginsGroup { get; }
}
