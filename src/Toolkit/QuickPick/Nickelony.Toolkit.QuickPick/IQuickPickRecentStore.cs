namespace Nickelony.Toolkit.QuickPick;

/// <summary>
/// Persists the keys of the items a user accepted, so a quick pick lists them first; a host implements it to keep them between runs.
/// </summary>
/// <remarks>
/// <para>
/// The store holds a document that the controller owns, as <c>IKeyBindingOverrideStore</c> does for the key-binding overrides: the controller loads
/// it once when it is created, applies the move-to-front and the capacity rules itself, and saves the whole document after each accept.
/// A store therefore needs no ordering logic. The controller never runs two calls at once, and it calls the store on its dispatcher thread
/// and resumes there, so the store may await freely.
/// </para>
/// <para>
/// The keys are kept by the prefix of the mode that listed the item. A store that fails to read returns an empty document, and one that fails
/// to write returns <see langword="false"/>, so a damaged file costs the recent items and nothing else. A store that throws is contained and reported
/// to the controller's fault callback.
/// </para>
/// <para>
/// The first query of a mode with recent items waits until the load ends. An accept never waits for a save: a save that is still running
/// when another accept arrives is followed by one save of the newest document, so a slow store skips the documents in between.
/// </para>
/// </remarks>
public interface IQuickPickRecentStore
{
	/// <summary>Reads the keys kept by an earlier run.</summary>
	/// <param name="cancellationToken">A token that can cancel the load; the controller cancels it when it is disposed.</param>
	/// <returns>The keys of each mode by its prefix, the latest first, or an empty document when nothing was kept.</returns>
	Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadAsync(CancellationToken cancellationToken);

	/// <summary>Keeps the keys of every mode.</summary>
	/// <param name="keysByPrefix">The keys of each mode by its prefix, the latest first, which replace the kept document.</param>
	/// <param name="cancellationToken">A token that can cancel the save; the controller cancels it when it is disposed.</param>
	/// <returns><see langword="true"/> when the keys were kept; otherwise, <see langword="false"/>.</returns>
	Task<bool> SaveAsync(IReadOnlyDictionary<string, IReadOnlyList<string>> keysByPrefix, CancellationToken cancellationToken);
}
