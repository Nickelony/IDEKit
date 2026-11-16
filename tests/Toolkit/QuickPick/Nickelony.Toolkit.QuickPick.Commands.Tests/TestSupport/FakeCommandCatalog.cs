using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands.Tests;

/// <summary>
/// A catalog whose commands change while the host runs, as the catalog of a host that loads scripts does.
/// </summary>
internal sealed class FakeCommandCatalog : ICommandCatalog
{
	private readonly List<CommandDescriptor> _descriptors = [];

	public IReadOnlyList<CommandDescriptor> Descriptors => [.. _descriptors];

	public void Add(CommandDescriptor descriptor) => _descriptors.Add(descriptor);

	public bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor)
	{
		descriptor = _descriptors.Find(candidate => candidate.Id == id);
		return descriptor is not null;
	}
}
