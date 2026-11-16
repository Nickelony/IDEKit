namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// An overrides store whose next document or failure a test sets, and which counts its loads and its saves.
/// </summary>
internal sealed class ScriptedOverrideStore(KeyBindingOverrides next) : IKeyBindingOverrideStore
{
	/// <summary>The document the next load returns.</summary>
	public KeyBindingOverrides Next { get; set; } = next;

	/// <summary>The exception every load throws while it is set, in place of returning <see cref="Next"/>.</summary>
	public Exception? LoadFailure { get; set; }

	/// <summary>The number of loads so far.</summary>
	public int LoadCount { get; private set; }

	/// <summary>The number of saves so far.</summary>
	public int SaveCount { get; private set; }

	public Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken)
	{
		LoadCount++;
		return LoadFailure is { } failure ? Task.FromException<KeyBindingOverrides>(failure) : Task.FromResult(Next);
	}

	public Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
	{
		SaveCount++;
		return Task.FromResult(true);
	}
}
