namespace Nickelony.CodeKit.Documents.Views.Tabs;

/// <summary>Says where the new group of a split goes in relation to the group that was split.</summary>
public enum EditorSplitKind
{
	/// <summary>The new group stands to the right, so the two groups are columns.</summary>
	Right = 1,

	/// <summary>The new group stands below, so the two groups are rows.</summary>
	Down = 2,
}
