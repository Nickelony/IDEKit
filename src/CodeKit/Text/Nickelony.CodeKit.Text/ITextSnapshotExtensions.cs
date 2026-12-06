namespace Nickelony.CodeKit.Text;

/// <summary>Provides helpers that read a whole <see cref="ITextSnapshot"/>.</summary>
public static class ITextSnapshotExtensions
{
	/// <summary>Retrieves the whole text of the snapshot.</summary>
	/// <param name="snapshot">The snapshot to read.</param>
	/// <returns>The text from offset zero to <see cref="ITextCharSource.TextLength"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call is <c>GetText(0, snapshot.TextLength)</c> of the interface, so an implementation with string-backed
	/// storage still returns its backing instance for the whole range instead of copying it.
	/// </remarks>
	public static string GetText(this ITextSnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		return snapshot.GetText(0, snapshot.TextLength);
	}
}
