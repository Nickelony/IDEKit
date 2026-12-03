namespace Nickelony.Toolkit.EditorGroups;

/// <summary>Checks that an arrangement can be read, so a layout applies all of it or none of it.</summary>
internal static class EditorArrangementValidation
{
	/// <summary>Checks an arrangement and lists the ids of its groups in layout order, the main area first.</summary>
	/// <param name="arrangement">The arrangement to check.</param>
	/// <param name="mainAreaId">The id the main area keeps when the arrangement names none.</param>
	/// <returns>The group ids, none of them repeated.</returns>
	/// <exception cref="ArgumentException">
	/// The arrangement cannot be read, and the layout stays as it was:
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The arrangement holds no main area or no list of floating areas, or the list holds a null area.
	/// </description>
	/// </item>
	/// <item><description>A node is null, is both a group and a split, or is neither.</description></item>
	/// <item>
	/// <description>
	/// A split has fewer than two children, an orientation that no member names, or shares that do not match
	/// its children or are not positive and finite.
	/// </description>
	/// </item>
	/// <item><description>A group id or an area id is named twice, or an id is empty.</description></item>
	/// <item><description>The main area has bounds or is maximized.</description></item>
	/// </list>
	/// </exception>
	internal static IReadOnlyList<string> Validate(EditorArrangement arrangement, string mainAreaId)
	{
		if (arrangement.Main is not { } main || arrangement.Floating is not { } floating)
			throw Unreadable("The arrangement holds no main area or no list of floating areas.");

		if (main.Bounds is not null || main.IsMaximized)
			throw Unreadable("The main area is the host's window, so it takes no bounds.");

		HashSet<string> areaIds = new(StringComparer.Ordinal);

		if (!areaIds.Add(ValidateId(main.Id ?? mainAreaId)))
			throw Unreadable("An area id is named twice.");

		foreach (EditorAreaArrangement area in floating)
		{
			if (area is null)
				throw Unreadable("The list of floating areas holds a null area.");

			if (area.Id is not null && !areaIds.Add(ValidateId(area.Id)))
				throw Unreadable($"The area id '{area.Id}' is named twice.");
		}

		List<string> groupIds = [];
		HashSet<string> seen = new(StringComparer.Ordinal);

		foreach (EditorAreaArrangement area in (EditorAreaArrangement[])[main, .. floating])
			ValidateNode(area.Root, seen, groupIds);

		return groupIds;
	}

	internal static bool IsGroup(EditorArrangementNode node) =>
		node.GroupId is not null && node.Orientation is null && node.Children is null && node.ReadShares() is null;

	private static void ValidateNode(EditorArrangementNode? node, HashSet<string> seen, List<string> groupIds)
	{
		if (node is null)
			throw Unreadable("An arrangement node is null.");

		if (IsGroup(node))
		{
			string id = ValidateId(node.GroupId);

			if (!seen.Add(id))
				throw Unreadable($"The group id '{id}' is named twice.");

			groupIds.Add(id);
			return;
		}

		if (node.GroupId is not null || node.Orientation is not { } orientation || node.Children is not { } children)
			throw Unreadable("A node is both a group and a split, or neither.");

		if (!Enum.IsDefined(orientation))
			throw Unreadable("A split has an orientation that no member names.");

		if (children.Count < 2)
			throw Unreadable("A split holds at least two children.");

		if (node.ReadShares() is { } shares)
		{
			if (shares.Count != children.Count)
				throw Unreadable("A split needs one share for each child.");

			if (shares.Any(static share => !double.IsFinite(share) || share <= 0))
				throw Unreadable("A share must be positive and finite.");
		}

		foreach (EditorArrangementNode? child in children)
			ValidateNode(child, seen, groupIds);
	}

	private static string ValidateId(string? id) => string.IsNullOrWhiteSpace(id) ? throw Unreadable("An id must not be empty.") : id;

	private static ArgumentException Unreadable(string message) => new(message);
}
