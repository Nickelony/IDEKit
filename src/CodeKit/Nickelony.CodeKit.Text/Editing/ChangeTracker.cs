using System.Diagnostics.CodeAnalysis;

namespace Nickelony.CodeKit.Text.Editing;

/// <summary>Records the changes made to a text and carries a batch of edits prepared against an earlier version through them.</summary>
/// <remarks>
/// <para>
/// A feature captures <see cref="Version"/> when it sends a request, and maps the answer's edits through the changes since with <see cref="TryMap"/>.
/// A change that overlaps the text an edit replaces refuses the whole batch, while a change before or after the replaced text moves the edit.
/// Text typed at either end of a replaced range stays outside it, so the edit keeps replacing the same text, and text typed at the offset of an empty
/// range moves the range after the typed text.
/// </para>
/// <para>
/// A mapped edit still replaces the same text, but the surroundings changed, so a feature whose answer depends on its surroundings, such as a rename,
/// refuses a stale answer instead of mapping it. The tracker is not thread-safe; it belongs to the thread that edits the text.
/// </para>
/// </remarks>
public sealed class ChangeTracker
{
	private readonly List<TextChange> _changes = [];

	// The version of the first recorded change, so a version that was discarded or reset is told apart from one that never existed.
	private long _firstVersion;

	/// <summary>The number of changes recorded so far, which advances by one for each recorded change and each <see cref="Reset"/>.</summary>
	public long Version => _firstVersion + _changes.Count;

	/// <summary>Records one change that replaced a range of the text.</summary>
	/// <param name="offset">The offset of the replaced range in the text before the change.</param>
	/// <param name="removedLength">The length of the replaced range.</param>
	/// <param name="insertedLength">The length of the text that replaced it.</param>
	/// <exception cref="ArgumentOutOfRangeException">An argument is negative.</exception>
	public void Record(int offset, int removedLength, int insertedLength)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfNegative(removedLength);
		ArgumentOutOfRangeException.ThrowIfNegative(insertedLength);

		_changes.Add(new TextChange(offset, removedLength, insertedLength));
	}

	/// <summary>Records one change that replaced a range of the text.</summary>
	/// <param name="change">The change, whose offset addresses the text before it.</param>
	/// <exception cref="ArgumentOutOfRangeException">A length or the offset of <paramref name="change"/> is negative.</exception>
	/// <remarks>
	/// A feature that tells typing inside a word from other typing, such as the carry of semantic tokens, needs the change
	/// to state <see cref="TextChange.InsertsWordCharacters"/>, which <see cref="TextChange.FromInsertedText"/> computes.
	/// </remarks>
	public void Record(TextChange change)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(change.Offset);
		ArgumentOutOfRangeException.ThrowIfNegative(change.RemovedLength);
		ArgumentOutOfRangeException.ThrowIfNegative(change.InsertedLength);

		_changes.Add(change);
	}

	/// <summary>Forgets the recorded changes and makes every earlier version unmappable, as a swap of the whole text does.</summary>
	public void Reset()
	{
		_firstVersion = Version + 1;
		_changes.Clear();
	}

	/// <summary>Forgets the changes recorded before a version, so a tracker that outlives its requests stays small.</summary>
	/// <param name="version">The oldest version that a request can still map from.</param>
	/// <remarks>
	/// Mapping from a version older than <paramref name="version"/> is refused afterwards. A version beyond <see cref="Version"/>
	/// discards everything.
	/// </remarks>
	public void Discard(long version)
	{
		long discarded = Math.Min(version - _firstVersion, _changes.Count);

		if (discarded <= 0)
			return;

		_changes.RemoveRange(0, (int)discarded);
		_firstVersion += discarded;
	}

	/// <summary>Returns the changes recorded since a version, in the order they were made.</summary>
	/// <param name="sinceVersion">The <see cref="Version"/> that was captured when the text matched what the caller computed.</param>
	/// <param name="changes">Receives a copy of the changes made since, or <see langword="null"/> when the tracker does not hold them.</param>
	/// <returns>
	/// <see langword="true"/> when the tracker holds every change since <paramref name="sinceVersion"/>, which is none when the version
	/// is the current one; <see langword="false"/> when the text was reset or the changes were discarded since, or the version is ahead
	/// of the tracker.
	/// </returns>
	public bool TryGetChangesSince(long sinceVersion, [NotNullWhen(true)] out IReadOnlyList<TextChange>? changes)
	{
		changes = null;

		if (sinceVersion < _firstVersion || sinceVersion > Version)
			return false;

		changes = _changes.GetRange((int)(sinceVersion - _firstVersion), (int)(Version - sinceVersion));
		return true;
	}

	/// <summary>Maps a batch prepared against the text at an earlier version to the text now.</summary>
	/// <param name="edits">The batch, whose ranges address the text at <paramref name="sinceVersion"/>.</param>
	/// <param name="sinceVersion">The <see cref="Version"/> that was captured when the text matched the batch.</param>
	/// <param name="mapped">The batch moved through the changes since, or <see langword="null"/> when it is refused.</param>
	/// <returns>
	/// <see langword="true"/> when no change overlaps the text an edit replaces; <see langword="false"/> when one does, when the text
	/// was reset since, or when the tracker does not hold the changes since <paramref name="sinceVersion"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="edits"/> is <see langword="null"/>.</exception>
	public bool TryMap(PreparedTextEdits edits, long sinceVersion, [NotNullWhen(true)] out PreparedTextEdits? mapped)
	{
		ArgumentNullException.ThrowIfNull(edits);

		mapped = null;

		if (sinceVersion < _firstVersion || sinceVersion > Version)
			return false;

		if (sinceVersion == Version)
		{
			mapped = edits;
			return true;
		}

		var operations = new List<TextEditOperation>(edits.Operations.Count);

		foreach (TextEditOperation operation in edits.Operations)
		{
			int start = operation.Range.Offset;
			int end = operation.Range.EndOffset;

			for (long index = sinceVersion - _firstVersion; index < _changes.Count; index++)
			{
				if (!TryMapThrough(_changes[(int)index], ref start, ref end))
					return false;
			}

			operations.Add(new TextEditOperation(new TextRange(start, end - start), operation.NewText, operation.EditIndex));
		}

		TextEditPreparationResult result = TextEditKernel.Prepare(operations);

		if (result.Issues.Count > 0)
			return false;

		mapped = result.Edits;
		return true;
	}

	private static bool TryMapThrough(TextChange change, ref int start, ref int end)
	{
		int changeEnd = change.Offset + change.RemovedLength;
		int delta = change.InsertedLength - change.RemovedLength;

		// A change that ends where the range starts, an insertion at the start included, moves the range after the changed text.
		if (changeEnd <= start)
		{
			start += delta;
			end += delta;

			return true;
		}

		// A change that starts where the range ends, an insertion at the end included, leaves the range as it is.
		if (change.Offset >= end)
			return true;

		return false;
	}
}
