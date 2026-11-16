using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Commands.Testing;

/// <summary>
/// A catalog whose commands a test replaces, which raises <see cref="CommandsChanged"/> after each replacement
/// with the ids that the replacement added, removed and replaced.
/// </summary>
internal sealed class FakeNotifyingCatalog(IReadOnlyList<CommandDescriptor> descriptors) : INotifyingCommandCatalog
{
	public event EventHandler<CommandsChangedEventArgs>? CommandsChanged;

	public IReadOnlyList<CommandDescriptor> Descriptors { get; private set; } = descriptors;

	public bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor)
	{
		descriptor = Descriptors.FirstOrDefault(candidate => candidate.Id == id);
		return descriptor is not null;
	}

	internal void Replace(IReadOnlyList<CommandDescriptor> descriptors)
	{
		IReadOnlyList<CommandDescriptor> previous = Descriptors;

		Descriptors = descriptors;

		string[] addedIds = [.. descriptors.Select(descriptor => descriptor.Id).Except(previous.Select(descriptor => descriptor.Id))];
		string[] removedIds = [.. previous.Select(descriptor => descriptor.Id).Except(descriptors.Select(descriptor => descriptor.Id))];

		string[] replacedIds =
		[
			.. descriptors
				.Where(descriptor => previous.Any(old => old.Id == descriptor.Id && !ReferenceEquals(old, descriptor)))
				.Select(descriptor => descriptor.Id),
		];

		CommandsChanged?.Invoke(this, new CommandsChangedEventArgs(addedIds, removedIds, replacedIds));
	}
}
