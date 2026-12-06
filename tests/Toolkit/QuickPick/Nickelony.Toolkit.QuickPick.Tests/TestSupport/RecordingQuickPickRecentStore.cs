namespace Nickelony.Toolkit.QuickPick.Tests;

/// <summary>
/// A recent store that keeps its document in memory, records every save and completes every call at once, so a test
/// reads what the controller persisted.
/// </summary>
internal sealed class RecordingQuickPickRecentStore(IReadOnlyDictionary<string, IReadOnlyList<string>>? initial = null) : IQuickPickRecentStore
{
	/// <summary>The documents the controller saved, in order.</summary>
	public List<IReadOnlyDictionary<string, IReadOnlyList<string>>> Saves { get; } = [];

	/// <summary>The token of each save, in order.</summary>
	public List<CancellationToken> SaveTokens { get; } = [];

	/// <summary>The document the next load returns.</summary>
	public IReadOnlyDictionary<string, IReadOnlyList<string>> Document { get; set; } = initial ?? new Dictionary<string, IReadOnlyList<string>>();

	/// <summary>The keys of a mode in the last saved document, or of the initial document before any save.</summary>
	public IReadOnlyList<string> KeysOf(string prefix) => Document.TryGetValue(prefix, out IReadOnlyList<string>? keys) ? keys : [];

	public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Document);

	public Task<bool> SaveAsync(IReadOnlyDictionary<string, IReadOnlyList<string>> keysByPrefix, CancellationToken cancellationToken)
	{
		Saves.Add(keysByPrefix);
		SaveTokens.Add(cancellationToken);
		Document = keysByPrefix;

		return Task.FromResult(true);
	}
}
