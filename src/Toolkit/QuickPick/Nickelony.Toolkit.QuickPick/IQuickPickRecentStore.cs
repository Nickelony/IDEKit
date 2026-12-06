namespace Nickelony.Toolkit.QuickPick;

/// <summary>
/// Persists the keys of the items a user accepted, so a quick pick lists them first; a host implements it to keep
/// them between runs.
/// </summary>
/// <remarks>
/// <para>
/// The store holds a document that the controller owns,
/// as <c>IKeyBindingOverrideStore</c> does for the key-binding overrides. The controller loads
/// it once when it is created, applies the move-to-front and capacity rules itself, and saves the whole
/// document after each accept, so a store needs no ordering logic. The controller never runs two
/// calls at once. It calls the store on its dispatcher thread and resumes there, so the store may await freely.
/// Members added after 1.0 arrive as default interface members, so a store that the host wrote keeps compiling.
/// </para>
/// <list type="bullet">
/// <item><description>The keys are kept by the prefix of the mode that listed the item.</description></item>
/// <item>
/// <description>
/// A store that cannot read its document throws <see cref="InvalidDataException"/> from <see cref="LoadAsync"/>,
/// as <c>IKeyBindingOverrideStore</c> does, and one that cannot open it now throws the <see cref="IOException"/> or the
/// <see cref="UnauthorizedAccessException"/> of the open. A store that fails to write returns <see langword="false"/>,
/// and the controller reports that to its fault callback.
/// </description>
/// </item>
/// <item>
/// <description>
/// A load that throws is reported to the controller's fault callback, and the quick pick lists without recent items.
/// The controller then saves nothing for the rest of its life, because the whole-document save would replace
/// the document it could not read. A store that prefers a fresh start returns an empty document instead.
/// </description>
/// </item>
/// <item><description>A store that throws from a save is contained and reported the same way.</description></item>
/// <item><description>The first query of a mode with recent items waits until the load ends.</description></item>
/// <item>
/// <description>
/// An accept never waits for a save. A save still running when another accept arrives is followed by one save
/// of the newest document, so a slow store skips the documents in between.
/// </description>
/// </item>
/// <item>
/// <description>
/// Disposing the controller cancels a load in flight and lets a requested save run to its end, so the key of the last
/// accept is kept when its command closes the quick pick.
/// </description>
/// </item>
/// </list>
/// </remarks>
public interface IQuickPickRecentStore
{
	/// <summary>Reads the keys kept by an earlier run.</summary>
	/// <param name="cancellationToken">
	/// A token that can cancel the load; the controller cancels it when it is disposed.
	/// </param>
	/// <returns>
	/// The keys of each mode by its prefix, the latest first, or an empty document when nothing was kept.
	/// </returns>
	/// <exception cref="InvalidDataException">
	/// The persisted document cannot be read at all, such as a file that is not valid JSON.
	/// </exception>
	/// <exception cref="IOException">
	/// The persisted document cannot be opened or read now, such as a file that another program holds.
	/// </exception>
	/// <exception cref="UnauthorizedAccessException">The process lacks the access to the persisted document.</exception>
	Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadAsync(CancellationToken cancellationToken);

	/// <summary>Keeps the keys of every mode.</summary>
	/// <param name="keysByPrefix">
	/// The keys of each mode by its prefix, the latest first, which replace the kept document.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that can cancel the save. The controller passes <see cref="CancellationToken.None"/>, because a requested
	/// save runs to its end.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the keys were kept; otherwise, <see langword="false"/>, which the controller reports to its
	/// fault callback.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	Task<bool> SaveAsync(IReadOnlyDictionary<string, IReadOnlyList<string>> keysByPrefix, CancellationToken cancellationToken);
}
