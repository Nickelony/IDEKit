using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Nickelony.Toolkit.TreeList.Wpf;

/// <summary>The element of one row of the list, which assistive technology reads as a tree item.</summary>
/// <remarks>
/// The list reuses a few of these for whichever rows are on screen, so the element holds the row it shows now and its peer reads the row when asked.
/// </remarks>
internal sealed class TreeListRowElement : Border
{
	private bool _isFocusAnnounced;

	internal TreeListRowElement(TreeListView view) => View = view;

	/// <summary>The list that the row belongs to.</summary>
	internal TreeListView View { get; }

	/// <summary>The row the element shows, or <see langword="null"/> while the element is unused.</summary>
	internal TreeListRow? Row { get; private set; }

	/// <summary>The rows that nest under this row and the row this row nests under, which assistive technology reads as the level.</summary>
	internal TreeListRowPlacement Placement { get; } = new();

	/// <summary>Binds the element to a row and tells assistive technology what changed.</summary>
	/// <param name="row">The row, or <see langword="null"/> when the element goes unused.</param>
	/// <param name="listHasFocus">
	/// Whether the keyboard focus is in the list, so the focused row is the focused element for assistive technology.
	/// </param>
	internal void SetRow(TreeListRow? row, bool listHasFocus)
	{
		TreeListRow? previous = Row;
		Row = row;

		bool isFocused = row is { IsFocused: true } && listHasFocus;

		if (UIElementAutomationPeer.FromElement(this) is TreeListRowAutomationPeer peer)
		{
			peer.NotifyRowChanged(previous, row);

			if (isFocused && !_isFocusAnnounced)
				peer.RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged);
		}

		_isFocusAnnounced = isFocused;
	}

	protected override AutomationPeer OnCreateAutomationPeer() => new TreeListRowAutomationPeer(this);
}
