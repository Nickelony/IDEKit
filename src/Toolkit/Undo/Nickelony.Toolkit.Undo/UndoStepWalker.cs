namespace Nickelony.Toolkit.Undo;

/// <summary>Follows which step lies over which one over any number of steps and histories.</summary>
internal static class UndoStepWalker
{
	/// <summary>
	/// Finds the done steps that lie over a step and under it at once, so none of them can be undone without the others.
	/// </summary>
	/// <remarks>
	/// A step that a run or a merge uses is passed over, because its entries cannot move to another step now. It is asked
	/// itself when that use ends.
	/// </remarks>
	internal static HashSet<UndoNode> FindCircle(UndoNode node)
	{
		HashSet<UndoNode> over = Reach(node, (reached, list) => FindOver(reached, list).Where(other => other.Pin is null));

		// Whatever lies between this step and one of these lies over this one too, so no other step needs the question.
		return over.Count == 0 ? over : Reach(node, (reached, list) => over.Where(other => other.IsOn(list) && reached.LiesOver(other, list)));
	}

	/// <summary>
	/// Finds the steps that would take a step along if they left: the done ones over a done step, and the undone ones
	/// under an undone one.
	/// </summary>
	/// <param name="node">The step.</param>
	/// <param name="openGroups">
	/// The open groups. One with a change under a done step that leaves is no whole step any more, so it leaves with the step
	/// once it commits and takes the steps under it along. A step holds another one through it too.
	/// </param>
	internal static HashSet<UndoNode> FindHolders(UndoNode node, IEnumerable<UndoOpenChange> openGroups)
	{
		if (!node.IsDone)
			return Reach(node, (reached, list) => list.Undone.Where(other => reached.LiesOver(other, list)));

		// Each group becomes a step once something reaches it, because a long one can hold thousands of changes that nothing reaches.
		Dictionary<UndoOpenChange, UndoNode> open = [];

		return Reach(node, (reached, list) =>
			FindOver(reached, list).Concat(openGroups.Where(group => group.Changes.Any(change => reached.LiesUnder(change, list))).Select(AsNode))
		);

		UndoNode AsNode(UndoOpenChange group)
		{
			if (!open.TryGetValue(group, out UndoNode? known))
				open.Add(group, known = group.ToNode());

			return known;
		}
	}

	private static IEnumerable<UndoNode> FindOver(UndoNode node, UndoStepList list) =>
		list.DoneSince(node.First).Where(other => other != node && other.LiesOver(node, list));

	/// <summary>Finds the steps that a relation connects to a step, one after the other.</summary>
	private static HashSet<UndoNode> Reach(UndoNode node, Func<UndoNode, UndoStepList, IEnumerable<UndoNode>> connected)
	{
		HashSet<UndoNode> found = [];
		Queue<UndoNode> open = new([node]);

		while (open.TryDequeue(out UndoNode? reached))
		{
			foreach (UndoNode other in reached.Lists.SelectMany(list => connected(reached, list)))
			{
				if (other != node && found.Add(other))
					open.Enqueue(other);
			}
		}

		return found;
	}
}
