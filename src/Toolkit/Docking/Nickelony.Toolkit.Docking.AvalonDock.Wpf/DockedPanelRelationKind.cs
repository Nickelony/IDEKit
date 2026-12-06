namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>Says where a panel stands next to the panel that <see cref="DockedPanel.AnchorId"/> names.</summary>
/// <remarks>
/// The set is closed because a panel stands on one side of its anchor or shares the tab group of the anchor.
/// </remarks>
public enum DockedPanelRelationKind
{
	/// <summary>The panel stands below the anchor, in the same column.</summary>
	Below = 1,

	/// <summary>The panel stands above the anchor, in the same column.</summary>
	Above = 2,

	/// <summary>The panel stands left of the anchor, in the same row.</summary>
	Left = 3,

	/// <summary>The panel stands right of the anchor, in the same row.</summary>
	Right = 4,

	/// <summary>The panel is a tab of the group that holds the anchor.</summary>
	TabbedWith = 5,
}
