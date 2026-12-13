using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>Names an item of the menu that AvalonDock shows for a panel, so a host gives each item an icon.</summary>
/// <remarks>
/// The set can grow when AvalonDock adds an item to its menu, so a host that switches over it keeps a default branch.
/// The theme of the manager decides which of the items its menu shows.
/// </remarks>
public enum DockedPanelMenuItemKind
{
	/// <summary>Floats the panel in a window of its own.</summary>
	[SuppressMessage(
		"Design",
		"CA1720:Identifier contains type name",
		Justification = "Float is the word that AvalonDock and its users have for a window of panels."
	)]
	Float = 1,

	/// <summary>Moves the panel into a standalone window.</summary>
	DetachToWindow = 2,

	/// <summary>Docks a floating panel back into the frame.</summary>
	Dock = 3,

	/// <summary>Docks the panel as a tab of the editor area.</summary>
	DockAsDocument = 4,

	/// <summary>Collapses the panel to a tab on the edge of the frame.</summary>
	AutoHide = 5,

	/// <summary>Closes the panel.</summary>
	Close = 6,

	/// <summary>Hides the panel until the host shows it again.</summary>
	Hide = 7,
}
