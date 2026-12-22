namespace Nickelony.Toolkit.Undo;

/// <summary>One item on the lists of a history, which every history that the entry spans shares.</summary>
/// <remarks>
/// The revisions are the states that the saved point compares: <see cref="Before"/> holds, for each history,
/// the revision that the history had before the entry ran, and <see cref="After"/> is the revision that the entry made.
/// An undo moves a history back to its <see cref="Before"/>.
/// </remarks>
internal sealed class UndoNode
{
	internal UndoNode(IUndoEntry entry, string description, string? author, UndoHistory[] histories, long[] before, long after, bool isGroup)
	{
		Entry = entry;
		Description = description;
		Author = author;
		Histories = histories;
		Before = before;
		After = after;
		IsGroup = isGroup;
		Bytes = entry.EstimatedBytes;

		foreach (UndoHistory history in histories)
		{
			if (history.Options.Dispatcher is { } dispatcher)
			{
				FallbackDispatcher = dispatcher;
				break;
			}
		}
	}

	internal IUndoEntry Entry { get; }

	internal string Description { get; }

	/// <summary>The author of the step, read once when it was committed, or <see langword="null"/> for none.</summary>
	internal string? Author { get; }

	/// <summary>The histories the entry sits on, in the order of their creation sequence numbers.</summary>
	internal UndoHistory[] Histories { get; }

	internal long[] Before { get; }

	internal long After { get; set; }

	internal bool IsGroup { get; }

	internal bool IsSpanning => Histories.Length > 1;

	/// <summary>Whether the entry left every history, so no list holds it.</summary>
	internal bool IsRemoved { get; set; }

	internal long Bytes { get; set; }

	/// <summary>The dispatcher of the first history that has one, for an entry that names none.</summary>
	internal IUiDispatcher? FallbackDispatcher { get; }

	internal long BeforeOf(UndoHistory history) => Before[Array.IndexOf(Histories, history)];

	/// <summary>Takes the entry off every history it sits on and queues its disposal.</summary>
	internal void RemoveEverywhereLocked(UndoChangeSet changes)
	{
		if (IsRemoved)
			return;

		IsRemoved = true;

		foreach (UndoHistory history in Histories)
			history.RemoveNodeLocked(this, changes);

		changes.Dispose(this);
	}
}
