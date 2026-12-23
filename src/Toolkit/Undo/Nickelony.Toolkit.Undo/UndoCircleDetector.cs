namespace Nickelony.Toolkit.Undo;

/// <summary>Finds the steps that cannot be undone without each other, because they lie over each other in a circle.</summary>
internal static class UndoCircleDetector
{
	/// <summary>Finds the done steps that lie over a step and under it at once, over any number of steps.</summary>
	/// <remarks>
	/// A step that a run or a merge uses is passed over, because its entries cannot move to another step now. It is asked
	/// itself when that use ends.
	/// </remarks>
	internal static HashSet<UndoNode> Find(UndoNode node)
	{
		HashSet<UndoNode> over = Reach(
			node,
			(reached, list) => list.DoneSince(reached.First).Where(other => other.Pin is null && other.LiesOver(reached, list))
		);

		// Whatever lies between this step and one of these lies over this one too, so no other step needs the question.
		return over.Count == 0 ? over : Reach(node, (reached, list) => over.Where(other => other.IsOn(list) && reached.LiesOver(other, list)));
	}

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
