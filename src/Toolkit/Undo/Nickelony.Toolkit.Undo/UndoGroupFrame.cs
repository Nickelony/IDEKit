namespace Nickelony.Toolkit.Undo;

/// <summary>The groups that an async flow is in, from the inner to the outer one.</summary>
/// <param name="Group">The group that the flow entered last.</param>
/// <param name="Outer">What the flow is in once the group ended, or <see langword="null"/> for nothing.</param>
/// <param name="Entry">
/// What stands for the handle that takes the flow out of the group again, or <see langword="null"/> for a flow that opened
/// the group.
/// </param>
/// <remarks>
/// A group can end in another flow than the one it opened in, which leaves its frame behind. Whoever reads the frames
/// finds the group that the ended one had joined there, or passes over it, so nothing relies on the frame being gone.
/// </remarks>
internal sealed record UndoGroupFrame(UndoGroup Group, UndoGroupFrame? Outer, object? Entry)
{
	/// <summary>Finds the group that the flow works in, which has its places and has not ended.</summary>
	internal UndoGroup? FindOpen() => OpenGroups().FirstOrDefault();

	/// <summary>
	/// What the groups hold that the flow works in, those of one author or, without one, those of all.
	/// </summary>
	internal UndoOpenChange[] OpenContents(UndoAuthorKey? author) =>
		[.. OpenGroups().Where(group => author is not { } one || group.Author == one.Name).SelectMany(group => group.OpenContents()).Distinct()];

	/// <summary>Leaves out the groups that ended, so a flow that opens one after the other keeps none of them.</summary>
	/// <remarks>
	/// A flow that entered a nested group is in the outer one only by way of it, so the nested one stays here as long as
	/// the outer one is open. A frame that a handle removes stays until then.
	/// </remarks>
	internal UndoGroupFrame? SkipClosed()
	{
		UndoGroupFrame? frame = this;

		while (frame is { Group.IsClosed: true, Entry: null } && (frame.Group.FindOpen() is not { } joined || joined == frame.Outer?.FindOpen()))
			frame = frame.Outer;

		return frame;
	}

	/// <summary>
	/// Takes the group out of the flow that an entry put there, with the groups that the flow opened since and that joined it.
	/// </summary>
	/// <remarks>
	/// Such a group can be open still, and what the flow recorded into it would go to the group that it left. A group that
	/// joined another one, or that the flow entered by a handle of its own, stays.
	/// </remarks>
	/// <returns>The remaining frames, which are the same ones when the entry put none of them there.</returns>
	internal UndoGroupFrame? Leave(object entry)
	{
		Stack<UndoGroupFrame> since = new();
		UndoGroupFrame? left = this;

		while (left is not null && left.Entry != entry)
		{
			since.Push(left);
			left = left.Outer;
		}

		if (left is null)
			return this;

		UndoGroupFrame? remaining = left.Outer;

		foreach (UndoGroupFrame frame in since.Where(frame => frame.Entry is not null || !frame.Group.IsJoinedWith(left.Group)))
			remaining = frame with { Outer = remaining };

		return remaining;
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
