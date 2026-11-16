using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// A catalog whose commands change while the server runs, as the catalog of a host that loads scripts does.
/// </summary>
internal sealed class FakeGrowingCatalog(params CommandDescriptor[] initial) : ICommandCatalog
{
	private readonly List<CommandDescriptor> _descriptors = [.. initial];

	public IReadOnlyList<CommandDescriptor> Descriptors
	{
		get
		{
			lock (_descriptors)
				return [.. _descriptors];
		}
	}

	public bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor)
	{
		lock (_descriptors)
			descriptor = _descriptors.Find(candidate => candidate.Id == id);

		return descriptor is not null;
	}

	public void Add(CommandDescriptor descriptor)
	{
		lock (_descriptors)
			_descriptors.Add(descriptor);
	}
}
