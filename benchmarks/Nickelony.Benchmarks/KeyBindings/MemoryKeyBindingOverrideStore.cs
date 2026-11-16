using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Benchmarks;

/// <summary>
/// An overrides store that keeps the last saved snapshot in memory, so a benchmark measures the service and not a file.
/// </summary>
internal sealed class MemoryKeyBindingOverrideStore : IKeyBindingOverrideStore
{
	private KeyBindingOverrides _overrides = new();

	public Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(_overrides);

	public Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
	{
		_overrides = snapshot;
		return Task.FromResult(true);
	}
}
