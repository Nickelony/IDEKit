using Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia;
using Nickelony.CodeKit.Documents.Views.Tabs;
using Nickelony.Toolkit.WorkspaceState;

namespace Nickelony.Samples.Avalonia;

/// <summary>Remembers where the groups, the floating windows and the panels of the dock stand, and puts them back when the sample starts.</summary>
/// <remarks>
/// <para>
/// The editor layout is saved as the <see cref="EditorLayoutState"/> that <see cref="EditorLayout.Capture"/> writes, and the panels as the records
/// of the dock, because the serializers of Dock read back neither. The tabs themselves come from the state of the tabs, which opens each remembered
/// file in one group, so a restore moves those tabs into the groups and windows of the saved state and arranges them. A file that a saved group names
/// and that has no open tab leaves its place empty, and a document that stood in several groups keeps its tab in the first one.
/// </para>
/// <para>
/// Every member runs on the UI thread.
/// </para>
/// </remarks>
internal sealed class SampleDockState
{
	private const string FileName = "dock-layout.json";

	private readonly SampleWorkbench _workbench;
	private readonly EditorDockPresenter _dock;

	private Task _pending = Task.CompletedTask;

	private bool _isRestored;
	private bool _mayWrite = true;
	private bool _isStopped;

	/// <param name="workbench">The workbench whose tabs the state arranges and whose folder keeps the state.</param>
	/// <param name="dock">The dock whose panels the state places.</param>
	internal SampleDockState(SampleWorkbench workbench, EditorDockPresenter dock)
	{
		_workbench = workbench;
		_dock = dock;

		workbench.Tabs.Layout.Changed += (_, _) => Save();
	}

	/// <summary>Reads the state and arranges the open tabs and the panels by it; a folder with no state keeps the dock as it starts.</summary>
	internal async Task RestoreAsync()
	{
		WorkspaceStateReadResult<SampleDockLayout> read = await _workbench.Files.State.ReadAsync(FileName, SampleDockSerialization.Default.SampleDockLayout);

		if (read.Outcome == WorkspaceStateReadOutcome.Read && read.Value is { Version: SampleDockLayout.CurrentVersion } state)
		{
			try
			{
				Arrange(state.Editors);
				_dock.RestorePanels(state.Panels);
			}
			catch (ArgumentException exception)
			{
				_mayWrite = false;
				_workbench.StatusBar.Report($"The remembered layout could not be applied ({exception.Message}); it stays as it is.");
			}
		}
		else if (read.Outcome != WorkspaceStateReadOutcome.Missing)
		{
			_mayWrite = false;
			_workbench.StatusBar.Report($"The remembered layout could not be read ({read.Exception?.Message ?? "unknown version"}); it stays as it is.");
		}

		_isRestored = true;

		Save();
	}

	/// <summary>Writes the state a last time, stops writing it, and answers when the last write ended.</summary>
	/// <remarks>
	/// The close of the workbench closes every tab, so a write after this one would remember an empty layout.
	/// </remarks>
	internal Task SaveAsync()
	{
		Save();

		_isStopped = true;

		return _pending;
	}

	private void Save()
	{
		if (!_isRestored || !_mayWrite || _isStopped)
			return;

		var layout = new SampleDockLayout(SampleDockLayout.CurrentVersion, _workbench.Tabs.Layout.Capture(), _dock.CapturePanels());

		_pending = WriteAsync(_pending, layout);
	}

	private async Task WriteAsync(Task previous, SampleDockLayout layout)
	{
		await previous;

		WorkspaceStateWriteResult result = await _workbench.Files.State.WriteAsync(FileName, layout, SampleDockSerialization.Default.SampleDockLayout);

		if (result.Outcome is WorkspaceStateWriteOutcome.Failed or WorkspaceStateWriteOutcome.PublishStateUnknown)
			_workbench.StatusBar.Report($"The layout could not be remembered: {result.Exception?.Message}");
	}

	// Moves the open tabs into the groups that the state lists, in strip order, and hands the shape of the groups and windows to the layout.
	private void Arrange(EditorLayoutState state)
	{
		EditorLayout layout = _workbench.Tabs.Layout;
		Dictionary<string, EditorGroup> placed = [];
		HashSet<EditorTab> used = [];
		EditorGroup? first = null;

		foreach (EditorGroupState saved in state.Groups)
		{
			List<EditorTab> tabs = [];

			foreach (EditorTabState savedTab in saved.Tabs)
			{
				EditorTab? tab = layout.Groups.SelectMany(group => group.Tabs).FirstOrDefault(candidate => !used.Contains(candidate) && candidate.DocumentUri.ToString() == savedTab.Document);

				if (tab is not null && used.Add(tab))
					tabs.Add(tab);
			}

			if (tabs.Count == 0)
				continue;

			EditorGroup target = first is null ? tabs[0].Group! : layout.MoveToNewGroup(tabs[0], first, EditorSplitKind.Right);

			first ??= target;

			for (int index = 1; index < tabs.Count; index++)
				layout.Move(tabs[index], target, index);

			placed[saved.Id] = target;
		}

		if (placed.Count == 0)
			return;

		EditorAreaArrangement[] floating =
		[
			.. state.Arrangement.Floating
				.Select(area => (Area: area, Root: Map(area.Root, id => placed.TryGetValue(id, out EditorGroup? group) ? group.Id : null)))
				.Where(pair => pair.Root is not null)
				.Select(pair => new EditorAreaArrangement
				{
					Root = pair.Root!,
					Bounds = pair.Area.Bounds,
					IsMaximized = pair.Area.IsMaximized,
				}),
		];

		// A saved main area that kept no tab leaves the main area as it stands, without the groups that the windows take.
		HashSet<string> taken = [.. floating.SelectMany(area => IdsOf(area.Root))];

		EditorArrangementNode main =
			Map(state.Arrangement.Main.Root, id => placed.TryGetValue(id, out EditorGroup? group) ? group.Id : null)
			?? Map(layout.Capture().Arrangement.Main.Root, id => taken.Contains(id) ? null : id)
			?? new EditorArrangementNode { GroupId = "restored-main" };

		layout.Arrange(new EditorArrangement { Main = new EditorAreaArrangement { Root = main }, Floating = floating });

		string? active = state.ActiveGroupId is { } id && placed.TryGetValue(id, out EditorGroup? activeGroup) ? activeGroup.Id : null;

		if (active is not null && layout.Groups.FirstOrDefault(group => group.Id == active)?.ActiveTab is { } activeTab)
			layout.Activate(activeTab);
	}

	// Gives the arrangement the ids that the function answers, and drops the groups that it answers no id for.
	private static EditorArrangementNode? Map(EditorArrangementNode node, Func<string, string?> rename)
	{
		if (node.GroupId is { } id)
			return rename(id) is { } renamed ? new EditorArrangementNode { GroupId = renamed } : null;

		List<EditorArrangementNode> children = [];
		List<double> sizes = [];
		IReadOnlyList<EditorArrangementNode> saved = node.Children ?? [];

		for (int i = 0; i < saved.Count; i++)
		{
			if (Map(saved[i], rename) is { } child)
			{
				children.Add(child);
				sizes.Add(node.Sizes is { } shares && i < shares.Count ? shares[i] : 1);
			}
		}

		return children.Count switch
		{
			0 => null,
			1 => children[0],

			_ => new EditorArrangementNode
			{
				Orientation = node.Orientation,
				Children = children,
				Sizes = sizes,
			},
		};
	}

	private static IEnumerable<string> IdsOf(EditorArrangementNode node) => node.GroupId is { } id ? [id] : (node.Children ?? []).SelectMany(IdsOf);
}
