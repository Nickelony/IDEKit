namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>Says which side of a group a new group of a split goes to.</summary>
public enum EditorSplitKind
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
