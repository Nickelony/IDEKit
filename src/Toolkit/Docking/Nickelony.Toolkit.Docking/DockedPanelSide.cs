namespace Nickelony.Toolkit.Docking;

/// <summary>Says which edge of the editor area a panel stands on.</summary>
/// <remarks>
/// The enum can grow as a layout offers another edge of the editor area, and an existing value keeps its meaning.
/// </remarks>
public enum DockedPanelSide
{
	/// <summary>The panel stands left of the editor area.</summary>
	Left = 1,

	/// <summary>The panel stands right of the editor area.</summary>
	Right = 2,

	/// <summary>The panel stands below the editor area.</summary>
	Bottom = 3,
}
