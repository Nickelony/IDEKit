using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Commands;

/// <summary>An immutable catalog of commands, found by id or by a former id.</summary>
/// <remarks>
/// A host whose commands change while it runs uses <see cref="MutableCommandCatalog"/>.
/// </remarks>
public sealed class CommandCatalog : ICommandCatalog
{
	private readonly CommandCatalogSnapshot _snapshot;

	/// <param name="descriptors">The commands to include. The catalog copies the list.</param>
	/// <exception cref="ArgumentNullException"><paramref name="descriptors"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The list contains a <see langword="null"/> entry, two commands share an id, or a former id of a command
	/// is the id or a former id of another.
	/// </exception>
	public CommandCatalog(IReadOnlyList<CommandDescriptor> descriptors)
	{
		ArgumentNullException.ThrowIfNull(descriptors);
		_snapshot = new CommandCatalogSnapshot(descriptors, nameof(descriptors));
	}

	/// <inheritdoc/>
	public IReadOnlyList<CommandDescriptor> Descriptors => _snapshot.Descriptors;

	/// <inheritdoc/>
	public bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor)
	{
		ArgumentNullException.ThrowIfNull(id);
		return _snapshot.TryGetDescriptor(id, out descriptor);
	}
}
