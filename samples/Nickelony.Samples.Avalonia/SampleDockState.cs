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
				SampleLayoutArranger.Arrange(_workbench.Tabs.Layout, state.Editors);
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
}
