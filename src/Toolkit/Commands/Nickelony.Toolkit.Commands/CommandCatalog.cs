using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Commands;

/// <summary>An immutable catalog of commands, found by id.</summary>
public sealed class CommandCatalog : ICommandCatalog
{
	private readonly Dictionary<string, CommandDescriptor> _descriptorsById;
	private readonly ReadOnlyCollection<CommandDescriptor> _descriptors;

	/// <param name="descriptors">The commands to include. The catalog copies the list.</param>
	/// <exception cref="ArgumentNullException"><paramref name="descriptors"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The list contains a <see langword="null"/> entry, or two commands share an id.</exception>
	public CommandCatalog(IReadOnlyList<CommandDescriptor> descriptors)
	{
		ArgumentNullException.ThrowIfNull(descriptors);

		_descriptorsById = new Dictionary<string, CommandDescriptor>(descriptors.Count, StringComparer.Ordinal);

		foreach (CommandDescriptor descriptor in descriptors)
		{
			if (descriptor is null)
				throw new ArgumentException("The descriptor list must not contain null entries.", nameof(descriptors));

			if (!_descriptorsById.TryAdd(descriptor.Id, descriptor))
				throw new ArgumentException($"Duplicate command id in catalog: {descriptor.Id}.", nameof(descriptors));
		}

		_descriptors = Array.AsReadOnly([.. descriptors]);
	}

	/// <inheritdoc/>
	public IReadOnlyList<CommandDescriptor> Descriptors => _descriptors;

	/// <inheritdoc/>
	public bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor)
	{
		ArgumentNullException.ThrowIfNull(id);

		return _descriptorsById.TryGetValue(id, out descriptor);
	}
}
