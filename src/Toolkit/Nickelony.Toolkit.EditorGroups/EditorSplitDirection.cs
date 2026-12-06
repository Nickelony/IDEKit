namespace Nickelony.Toolkit.EditorGroups;

/// <summary>Says which side of a group a new group of a split goes to.</summary>
/// <remarks>The set is closed because a new group goes to one of the four sides of its group.</remarks>
public enum EditorSplitDirection
{
	/// <summary>The new group stands to the right, so the two groups are columns.</summary>
	Right = 1,

	/// <summary>The new group stands below, so the two groups are rows.</summary>
	Down = 2,

	/// <summary>The new group stands to the left, so the two groups are columns.</summary>
	Left = 3,

	/// <summary>The new group stands above, so the two groups are rows.</summary>
	Up = 4,
}
