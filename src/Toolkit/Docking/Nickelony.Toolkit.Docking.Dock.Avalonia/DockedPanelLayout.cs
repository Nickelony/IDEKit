using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Core;
using DockOrientation = Dock.Model.Core.Orientation;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia;

/// <summary>
/// Holds the panels of an application as tool docks on three edges of the editor area, and rebuilds the frame
/// around the area when they change.
/// </summary>
/// <remarks>
/// The frame is a row of the left dock, the center and the right dock, and the center is a column of the editor area
/// and the bottom dock. A side that holds no shown panel has no dock in the frame, so the editor area takes its room.
/// </remarks>
internal sealed class DockedPanelLayout
{
	private const double DefaultPanelShare = 0.2;
	private const double MinPanelShare = 0.05;
	private const double MaxPanelShare = 0.8;

	private readonly Factory _factory;

	private readonly ProportionalDock _frame;
	private readonly ProportionalDock _center;

	private readonly IDockable _area;
	private readonly Dictionary<DockedPanelSide, ToolDock> _docks = [];
	private readonly List<Entry> _entries = [];

	internal DockedPanelLayout(Factory factory, ProportionalDock frame, ProportionalDock center, IDockable area)
	{
		_factory = factory;
		_frame = frame;
		_center = center;
		_area = area;

		_docks[DockedPanelSide.Left] = CreateDock("panels-left", Alignment.Left);
		_docks[DockedPanelSide.Right] = CreateDock("panels-right", Alignment.Right);
		_docks[DockedPanelSide.Bottom] = CreateDock("panels-bottom", Alignment.Bottom);

		_frame.Orientation = DockOrientation.Horizontal;
		_center.Orientation = DockOrientation.Vertical;
	}

	internal void Initialize() => Rebuild();

	internal void Add(DockedPanel panel)
	{
		Remember();

		var tool = new Tool
		{
			Id = panel.Id,
			Title = panel.Title,
			Content = panel.Content,
			CanClose = false,
			CanFloat = false,
			CanPin = false,
		};

		_entries.Add(new Entry(Id: panel.Id, tool, Side: panel.Side, Share: ClampShare(panel.Share, DefaultPanelShare), IsVisible: true));

		Rebuild();
	}

	internal bool Contains(string id) => _entries.Exists(entry => entry.Id == id);

	internal bool IsVisible(string id) => _entries.Find(entry => entry.Id == id)?.IsVisible ?? false;

	internal void SetVisible(string id, bool isVisible)
	{
		int index = _entries.FindIndex(entry => entry.Id == id);

		if (index < 0 || _entries[index].IsVisible == isVisible)
			return;

		Remember();

		_entries[index] = _entries[index] with { IsVisible = isVisible };

		Rebuild();
	}

	internal IReadOnlyList<DockedPanelState> Capture()
	{
		Remember();

		return
		[
			.. _entries.Select(entry => new DockedPanelState
			{
				Id = entry.Id,
				Side = entry.Side,
				Share = entry.Share,
				IsVisible = entry.IsVisible,
			}),
		];
	}

	internal void Restore(IReadOnlyList<DockedPanelState> states)
	{
		Remember();

		List<int> named = [];

		foreach (DockedPanelState state in states)
		{
			int index = _entries.FindIndex(entry => entry.Id == state.Id);

			if (index >= 0 && Enum.IsDefined(state.Side))
			{
				_entries[index] = _entries[index] with
				{
					Side = state.Side,
					Share = ClampShare(state.ReadShare(), _entries[index].Share),
					IsVisible = state.IsVisible,
				};

				if (!named.Contains(index))
					named.Add(index);
			}
		}

		// The panels that the records name take the places of those panels in the order of the records, so a saved order of the tabs of a dock returns.
		Entry[] byRecord = [.. named.Select(index => _entries[index])];

		foreach ((int slot, Entry entry) in named.Order().Zip(byRecord))
			_entries[slot] = entry;

		Rebuild();
	}

	// Reads what the user changed in the docks: the share that a dragged splitter gave a dock, which the model holds as the proportion of the dock, and
	// the order of the tabs of a dock, which a drag of a tab changes.
	private void Remember()
	{
		foreach ((DockedPanelSide side, ToolDock dock) in _docks)
		{
			if (dock.VisibleDockables is not { Count: > 0 } tools)
				continue;

			if (double.IsFinite(dock.Proportion) && dock.Proportion > 0)
			{
				for (int i = 0; i < _entries.Count; i++)
				{
					if (_entries[i].Side == side)
						_entries[i] = _entries[i] with { Share = Math.Clamp(dock.Proportion, MinPanelShare, MaxPanelShare) };
				}
			}

			RememberOrder(side, tools);
		}
	}

	// Puts the shown panels of a side in the order that the tabs of its dock have, in the places those panels hold among the entries.
	private void RememberOrder(DockedPanelSide side, IList<IDockable> tools)
	{
		int[] slots = [.. Enumerable.Range(0, _entries.Count).Where(index => _entries[index].Side == side && _entries[index].IsVisible)];
		Entry[] ordered = [.. tools.OfType<Tool>().Select(tool => _entries.Find(entry => ReferenceEquals(entry.Tool, tool))).OfType<Entry>()];

		if (ordered.Length != slots.Length)
			return;

		for (int i = 0; i < slots.Length; i++)
			_entries[slots[i]] = ordered[i];
	}

	private void Rebuild()
	{
		foreach ((DockedPanelSide side, ToolDock dock) in _docks)
		{
			IDockable[] tools = [.. _entries.Where(entry => entry.Side == side && entry.IsVisible).Select(entry => (IDockable)entry.Tool)];

			dock.VisibleDockables = _factory.CreateList(tools);
			dock.ActiveDockable = tools.FirstOrDefault();
			dock.Proportion = _entries.Where(entry => entry.Side == side).Select(entry => entry.Share).DefaultIfEmpty(DefaultPanelShare).First();

			foreach (IDockable tool in tools)
				_factory.InitDockable(tool, dock);
		}

		ToolDock left = _docks[DockedPanelSide.Left];
		ToolDock right = _docks[DockedPanelSide.Right];
		ToolDock bottom = _docks[DockedPanelSide.Bottom];

		SetChildren(_center, [_area, .. Shown(bottom)], areaShare: 1 - (Shown(bottom).Any() ? bottom.Proportion : 0));

		SetChildren(
			parent: _frame,
			children: [.. Shown(left), _center, .. Shown(right)],
			areaShare: 1 - Share(left) - Share(right),
			centerOnly: true
		);
	}

	private static double ClampShare(double share, double fallback) =>
		Math.Clamp(double.IsFinite(share) ? share : fallback, MinPanelShare, MaxPanelShare);

	private static IEnumerable<ToolDock> Shown(ToolDock dock) => dock.VisibleDockables?.Count > 0 ? [dock] : [];

	private static double Share(ToolDock dock) => dock.VisibleDockables?.Count > 0 ? dock.Proportion : 0;

	private void SetChildren(ProportionalDock parent, IDockable[] children, double areaShare, bool centerOnly = false)
	{
		List<IDockable> list = [];

		foreach (IDockable child in children)
		{
			if (list.Count > 0)
				list.Add(new ProportionalDockSplitter());

			if (centerOnly ? ReferenceEquals(child, _center) : ReferenceEquals(child, _area))
				child.Proportion = Math.Max(areaShare, MinPanelShare);

			list.Add(child);
		}

		parent.VisibleDockables = _factory.CreateList([.. list]);

		foreach (IDockable child in list)
			_factory.InitDockable(child, parent);
	}

	private static ToolDock CreateDock(string id, Alignment alignment)
	{
		return new()
		{
			Id = id,
			Title = id,
			Alignment = alignment,
			CanFloat = false,
			CanClose = false,
		};
	}

	private sealed record Entry(string Id, Tool Tool, DockedPanelSide Side, double Share, bool IsVisible);
}
