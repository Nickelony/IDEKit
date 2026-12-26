namespace Nickelony.Toolkit.Undo;

/// <summary>The groups that an async flow is in, from the inner to the outer one.</summary>
/// <param name="Group">The group that the flow opened last.</param>
/// <param name="Outer">What the flow is in once the group ended, or <see langword="null"/> for nothing.</param>
/// <remarks>
/// A group can end in another flow than the one it opened in, which leaves its frame behind. Whoever reads the frames
/// finds the group that the ended one had joined there, or passes over it, so nothing relies on the frame being gone.
/// </remarks>
internal sealed record UndoGroupFrame(UndoGroup Group, UndoGroupFrame? Outer)
{
	/// <summary>Finds the group that the flow works in, which has its places and has not ended.</summary>
	internal UndoGroup? FindOpen() => OpenGroups().FirstOrDefault();

	/// <summary>
	/// What the groups hold that the flow works in, those of one author or, without one, those of all.
	/// </summary>
	internal IEnumerable<UndoOpenChange> OpenContents(UndoAuthorKey? author)
	{
		HashSet<UndoGroup> met = [];
		return OpenGroups().Where(group => author is not { } one || group.Author == one.Name).SelectMany(group => group.OpenContents(met));
	}

	/// <summary>Leaves out the groups that ended, so a flow that opens one after the other keeps none of them.</summary>
	internal UndoGroupFrame? SkipClosed()
	{
		UndoGroupFrame? frame = this;

		while (frame is { Group.IsClosed: true })
			frame = frame.Outer;

		return frame;
	}

	private IEnumerable<UndoGroup> OpenGroups()
	{
		for (UndoGroupFrame? frame = this; frame is not null; frame = frame.Outer)
		{
			if (frame.Group.FindOpen() is { } open)
				yield return open;
		}
	}
}
