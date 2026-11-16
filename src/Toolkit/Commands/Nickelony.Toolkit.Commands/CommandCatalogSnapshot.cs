using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Commands;

/// <summary>
/// An immutable list of commands with the lookup by id and by former id that every catalog shares, so one validation
/// serves them all.
/// </summary>
internal sealed class CommandCatalogSnapshot
{
	private readonly Dictionary<string, CommandDescriptor> _descriptorsById;
	private readonly Dictionary<string, CommandDescriptor> _descriptorsByFormerId = new(StringComparer.Ordinal);

	/// <param name="descriptors">The commands to include. The snapshot copies the list.</param>
	/// <param name="parameterName">The name that an <see cref="ArgumentException"/> reports for the list.</param>
	/// <exception cref="ArgumentException">
	/// The list contains a <see langword="null"/> entry, two commands share an id, or a former id of a command
	/// is the id or a former id of another.
	/// </exception>
	internal CommandCatalogSnapshot(IReadOnlyList<CommandDescriptor> descriptors, string parameterName)
	{
		_descriptorsById = new Dictionary<string, CommandDescriptor>(descriptors.Count, StringComparer.Ordinal);

		foreach (CommandDescriptor descriptor in descriptors)
		{
			if (descriptor is null)
				throw new ArgumentException("The descriptor list must not contain null entries.", parameterName);

			if (!_descriptorsById.TryAdd(descriptor.Id, descriptor))
				throw new ArgumentException($"Duplicate command id in catalog: {descriptor.Id}.", parameterName);
		}

		foreach (CommandDescriptor descriptor in descriptors)
		{
			foreach (string formerId in descriptor.FormerIds)
			{
				if (_descriptorsById.ContainsKey(formerId) || !_descriptorsByFormerId.TryAdd(formerId, descriptor))
				{
					throw new ArgumentException(
						$"The former id '{formerId}' of the command '{descriptor.Id}' already names another command.",
						parameterName
					);
				}
			}
		}

		Descriptors = Array.AsReadOnly([.. descriptors]);
	}

	internal ReadOnlyCollection<CommandDescriptor> Descriptors { get; }

	internal bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor) =>
		_descriptorsById.TryGetValue(id, out descriptor) || _descriptorsByFormerId.TryGetValue(id, out descriptor);
}
