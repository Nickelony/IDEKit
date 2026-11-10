using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Benchmarks;

/// <summary>An overrides store that keeps the last saved snapshot in memory, so a benchmark measures the service and not a file.</summary>
internal sealed class MemoryKeyBindingOverrideStore : IKeyBindingOverrideStore
{
	private KeyBindingOverrides _overrides = new();

	public KeyBindingOverrides Load() => _overrides;

	public bool Save(KeyBindingOverrides snapshot)
	{
		_overrides = snapshot;

		return true;
	}
}
