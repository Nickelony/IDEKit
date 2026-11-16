using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Toolkit.Testing;

/// <summary>
/// In-memory overrides store that records the snapshots it is asked to persist and completes every call at once.
/// </summary>
internal sealed class RecordingOverrideStore : IKeyBindingOverrideStore
{
	private readonly KeyBindingOverrides _loaded;
	private readonly Func<KeyBindingOverrides, bool> _save;

	internal RecordingOverrideStore(KeyBindingOverrides? overrides = null, Func<KeyBindingOverrides, bool>? save = null)
	{
		_loaded = overrides ?? new KeyBindingOverrides();
		_save = save ?? (_ => true);
	}

	internal int SaveCount { get; private set; }

	public Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(_loaded);

	public Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
	{
		SaveCount++;
		return Task.FromResult(_save(snapshot));
	}
}
