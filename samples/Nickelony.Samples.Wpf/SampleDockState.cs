using Nickelony.CodeKit.Documents.Views.Docking;
using Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf;
using Nickelony.CodeKit.Documents.Views.Tabs;
using Nickelony.Toolkit.WorkspaceState;

namespace Nickelony.Samples.Wpf;

/// <summary>Remembers where the groups, the floating windows and the panels of the dock stand, and puts them back when the sample starts.</summary>
/// <remarks>
/// <para>
/// The editor layout is saved as the <see cref="EditorLayoutState"/> that <see cref="EditorLayout.Capture"/> writes, and the panels as the text
/// that AvalonDock writes for its own layout. The tabs themselves come from the state of the tabs, which opens each remembered file in one group,
/// so a restore moves those tabs into the groups and windows of the saved state and arranges them.
/// </para>
/// <para>
/// A person saves the arrangement under a name, switches between the saved layouts and deletes one, and <see cref="Layouts"/> keeps
/// them in the same file. A switch keeps what the person arranged in the layout that it leaves, and applies the other one the way a restore applies
/// the saved state.
/// </para>
/// <para>
/// Every member runs on the UI thread.
/// </para>
/// </remarks>
internal sealed class SampleDockState
{
	private const string FileName = "dock-layout.json";

	private readonly SampleWorkbench _workbench;
	private readonly EditorAvalonDockPresenter _dock;

	private DockingLayoutStore _layouts = new();

	private Task _pending = Task.CompletedTask;

	private bool _isRestored;
	private bool _mayWrite = true;
	private bool _isStopped;

	/// <param name="workbench">The workbench whose tabs the state arranges and whose folder keeps the state.</param>
	/// <param name="dock">The dock whose panels the state places.</param>
	internal SampleDockState(SampleWorkbench workbench, EditorAvalonDockPresenter dock)
	{
		_workbench = workbench;
		_dock = dock;

		workbench.Tabs.Layout.Changed += (_, _) => Save();
	}

	/// <summary>The layouts that a person saved by name, which the Layout menu lists.</summary>
	internal DockingLayoutStore Layouts => _layouts;

	/// <summary>Reads the state and arranges the open tabs and the panels by it; a folder with no state keeps the dock as it starts.</summary>
	internal async Task RestoreAsync()
	{
		WorkspaceStateReadResult<SampleDockLayout> read = await _workbench.Files.State.ReadAsync(FileName, SampleDockSerialization.Default.SampleDockLayout);

		if (read.Outcome == WorkspaceStateReadOutcome.Read && read.Value is { Version: SampleDockLayout.CurrentVersion } state)
		{
			try
			{
				SampleLayoutArranger.Arrange(_workbench.Tabs.Layout, state.Editors);
				_dock.RestorePanels(state.Panels);

				_layouts = new DockingLayoutStore(state.Layouts);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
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

		// The default layout is the arrangement that the sample starts with until a person arranges it, so a switch back to it has a state to apply.
		if (_layouts.Default is null && _layouts.ActiveName is null)
			_layouts.SaveActive(_workbench.Tabs.Layout.Capture(), _dock.CapturePanels());

		_isRestored = true;

		Save();
	}

	/// <summary>Writes the state a last time, stops writing it, and answers when the last write ended.</summary>
	/// <remarks>
	/// The close of the workbench closes every tab, so a write after this one would remember an empty layout.
	/// </remarks>
	internal Task SaveAsync()
	{
		_layouts.SaveActive(_workbench.Tabs.Layout.Capture(), _dock.CapturePanels());

		Save();

		_isStopped = true;

		return _pending;
	}

	private void Save()
	{
		if (!_isRestored || !_mayWrite || _isStopped)
			return;

		var layout = new SampleDockLayout(Version: SampleDockLayout.CurrentVersion, Editors: _workbench.Tabs.Layout.Capture(), Panels: _dock.CapturePanels(), Layouts: _layouts.Capture());

		_pending = WriteAsync(_pending, layout);
	}

	private async Task WriteAsync(Task previous, SampleDockLayout layout)
	{
		await previous;

		WorkspaceStateWriteResult result = await _workbench.Files.State.WriteAsync(FileName, layout, SampleDockSerialization.Default.SampleDockLayout);

		if (result.Outcome is WorkspaceStateWriteOutcome.Failed or WorkspaceStateWriteOutcome.PublishStateUnknown)
			_workbench.StatusBar.Report($"The layout could not be remembered: {result.Exception?.Message}");
	}

	/// <summary>Saves the arrangement that stands now under a name, and makes it the layout in force.</summary>
	/// <param name="name">The name; a name that a saved layout has replaces that layout.</param>
	internal void SaveLayout(string name)
	{
		// The default layout keeps what stands now when a layout of a name takes its place as the layout in force.
		if (_layouts.ActiveName is null)
			_layouts.SaveActive(_workbench.Tabs.Layout.Capture(), _dock.CapturePanels());

		_ = _layouts.Save(name, _workbench.Tabs.Layout.Capture(), _dock.CapturePanels());

		Save();
	}

	/// <summary>
	/// Keeps what a person arranged in the layout in force, and applies another one: a saved layout by its name, or the default layout.
	/// </summary>
	/// <param name="name">The name of a saved layout, or <see langword="null"/> for the default layout.</param>
	/// <returns><see langword="false"/> when no saved layout has the name, and the layout in force stays.</returns>
	internal bool SwitchLayout(string? name)
	{
		// Choosing the layout in force again restores what was saved, so what stands now is not saved over it.
		if (!string.Equals(name, _layouts.ActiveName, StringComparison.OrdinalIgnoreCase))
			_layouts.SaveActive(_workbench.Tabs.Layout.Capture(), _dock.CapturePanels());

		if (!_layouts.TrySwitch(name, out DockingNamedLayout? layout))
			return false;

		Apply(layout);
		Save();

		return true;
	}

	/// <summary>Deletes the saved layout in force, and applies the default layout.</summary>
	/// <returns><see langword="false"/> while the default layout is in force, which cannot be deleted.</returns>
	internal bool DeleteLayout()
	{
		if (_layouts.ActiveName is not { } name || !_layouts.Delete(name))
			return false;

		_ = _layouts.TrySwitch(name: null, out DockingNamedLayout? layout);

		Apply(layout);
		Save();

		return true;
	}

	// A layout that the person never saved for the default leaves the arrangement as it stands.
	private void Apply(DockingNamedLayout? layout)
	{
		if (layout is null)
			return;

		try
		{
			SampleLayoutArranger.Arrange(_workbench.Tabs.Layout, layout.Editors);
			_dock.RestorePanels(layout.Panels);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_workbench.StatusBar.Report($"The layout could not be applied ({exception.Message}); it stays as it is.");
		}
	}
}
