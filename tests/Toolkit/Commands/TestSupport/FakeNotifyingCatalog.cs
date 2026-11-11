using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Commands.Testing;

/// <summary>A catalog whose commands a test replaces, which raises <see cref="Changed"/> after each replacement.</summary>
internal sealed class FakeNotifyingCatalog(IReadOnlyList<CommandDescriptor> descriptors) : INotifyingCommandCatalog
{
	private IReadOnlyList<CommandDescriptor> _descriptors = descriptors;

	public event EventHandler? Changed;

	public IReadOnlyList<CommandDescriptor> Descriptors => _descriptors;

	public bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor)
	{
		descriptor = _descriptors.FirstOrDefault(candidate => candidate.Id == id);
		return descriptor is not null;
	}

	internal void Replace(IReadOnlyList<CommandDescriptor> descriptors)
	{
		_descriptors = descriptors;
		Changed?.Invoke(this, EventArgs.Empty);
	}
}
