using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Core;
using DockOrientation = Dock.Model.Core.Orientation;

namespace Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia;

/// <summary>
/// Holds the panels of an application as tool docks on three edges of the editor area, and rebuilds the frame around the area when they change.
/// </summary>
/// <remarks>
/// The frame is a row of the left dock, the center and the right dock, and the center is a column of the editor area and the bottom dock.
/// A side that holds no shown panel has no dock in the frame, so the editor area takes its room.
/// </remarks>
internal sealed class DockedPanelLayout
{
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
		var tool = new Tool
		{
			Id = panel.Id,
			Title = panel.Title,
			Content = panel.Content,
			CanClose = false,
			CanFloat = false,
			CanPin = false,
		};

		_entries.Add(new Entry(Id: panel.Id, tool, Side: panel.Side, Size: panel.Size, IsVisible: true));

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
				Size = entry.Size,
				IsVisible = entry.IsVisible,
			}),
		];
	}

	internal void Restore(IReadOnlyList<DockedPanelState> states)
	{
		foreach (DockedPanelState state in states)
		{
			int index = _entries.FindIndex(entry => entry.Id == state.Id);

			if (index >= 0 && Enum.IsDefined(state.Side))
			{
				_entries[index] = _entries[index] with
				{
					Side = state.Side,
					Size = Math.Clamp(double.IsFinite(state.Size) ? state.Size : _entries[index].Size, MinPanelShare, MaxPanelShare),
					IsVisible = state.IsVisible,
				};
			}
		}

		Rebuild();
	}

	// Reads the share that a person gave a dock by dragging its splitter, because the model holds it as the proportion of the dock.
	private void Remember()
	{
		foreach ((DockedPanelSide side, ToolDock dock) in _docks)
		{
			if (dock.VisibleDockables is not { Count: > 0 } || !double.IsFinite(dock.Proportion) || dock.Proportion <= 0)
				continue;

			for (int i = 0; i < _entries.Count; i++)
			{
				if (_entries[i].Side == side)
					_entries[i] = _entries[i] with { Size = Math.Clamp(dock.Proportion, MinPanelShare, MaxPanelShare) };
			}
		}
	}

	private void Rebuild()
	{
		foreach ((DockedPanelSide side, ToolDock dock) in _docks)
		{
			IDockable[] tools = [.. _entries.Where(entry => entry.Side == side && entry.IsVisible).Select(entry => (IDockable)entry.Tool)];

			dock.VisibleDockables = _factory.CreateList(tools);
			dock.ActiveDockable = tools.FirstOrDefault();
			dock.Proportion = _entries.Where(entry => entry.Side == side).Select(entry => entry.Size).DefaultIfEmpty(0.2).First();

			foreach (IDockable tool in tools)
				_factory.InitDockable(tool, dock);
		}

		ToolDock left = _docks[DockedPanelSide.Left];
		ToolDock right = _docks[DockedPanelSide.Right];
		ToolDock bottom = _docks[DockedPanelSide.Bottom];

		SetChildren(_center, [_area, .. Shown(bottom)], areaShare: 1 - (Shown(bottom).Any() ? bottom.Proportion : 0));
		SetChildren(parent: _frame, children: [.. Shown(left), _center, .. Shown(right)], areaShare: 1 - Share(left) - Share(right), centerOnly: true);
	}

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

	private sealed record Entry(string Id, Tool Tool, DockedPanelSide Side, double Size, bool IsVisible);
}
