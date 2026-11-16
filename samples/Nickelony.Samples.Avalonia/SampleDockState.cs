using System.Text.Json;
using Nickelony.CodeKit.Documents.Views.Docking;
using Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia;
using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.Toolkit.WorkspaceState;

namespace Nickelony.Samples.Avalonia;

/// <summary>
/// Remembers where the groups, the floating windows and the panels of the dock stand,
/// and puts them back when the sample starts.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>The editor layout is saved as the <see cref="EditorLayoutState"/> that <see cref="EditorLayout.Capture"/> writes, and the panels as dock records, because the serializers of Dock read back neither.</description></item>
/// <item><description>The tabs come from the state of the tabs, which opens each remembered file in one group, and a restore moves them into the saved groups and windows.</description></item>
/// <item><description>A group that names a file with no open tab stays empty, and a document in several groups keeps its tab in the first.</description></item>
/// <item><description>The user saves the arrangement under a name and switches between the saved layouts, which <see cref="Layouts"/> keeps in the same file.</description></item>
/// <item><description>A switch keeps what the user arranged in the layout it leaves and applies the other the way a restore does. The default layout is the arrangement the sample started with, which no switch changes, so choosing it brings back a panel the user hid or moved.</description></item>
/// <item><description>Every member runs on the UI thread.</description></item>
/// </list>
/// </remarks>
internal sealed class SampleDockState
{
	/// <summary>The name of the file in the state folder that keeps the dock.</summary>
	internal const string FileName = "dock-layout.json";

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

	/// <summary>The layouts that the user saved by name, which the Layout menu lists.</summary>
	internal DockingLayoutStore Layouts { get; private set; } = new();

	/// <summary>Reads the state and arranges the open tabs and the panels by it.</summary>
	/// <remarks>
	/// <para>
	/// A folder with no state, a file that holds another version, and a file whose text is damaged all keep the dock
	/// as it starts, and the next save replaces the file, without a message: the arrangement is cheap to rebuild
	/// and the file holds nothing the sample can read back.
	/// </para>
	/// <para>
	/// Two outcomes report to the status bar, because the user loses something. A file that could not be opened
	/// or read may be intact, so it stays as it is and nothing is written over it. A saved arrangement
	/// that could not be applied is replaced at the next save, and the layouts that the user saved by name are kept.
	/// </para>
	/// </remarks>
	internal async Task RestoreAsync()
	{
		WorkspaceStateReadResult<SampleDockLayout> read = await _workbench.Files.State.ReadAsync(
			FileName,
			SampleDockSerialization.Default.SampleDockLayout
		);

		if (read.Outcome == WorkspaceStateReadOutcome.Read && read.Value is { Version: SampleDockLayout.CurrentVersion } state)
		{
			Layouts = new DockingLayoutStore(state.Layouts);

			try
			{
				SampleLayoutArranger.Arrange(_workbench.Tabs.Layout, state.Editors);
				_dock.RestorePanels(state.Panels);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				_workbench.StatusBar.Report($"The remembered layout could not be applied ({exception.Message}); the arrangement shown replaces it.");
			}
		}
		else if (IsOpenFailure(read))
		{
			_mayWrite = false;

			_workbench.StatusBar.Report(
				$"The remembered layout could not be read ({read.Exception?.Message ?? "unknown reason"}); it stays as it is."
			);
		}

		// The default layout is the arrangement that the sample starts with, so a switch back to it has a state to apply.
		if (Layouts.Default is null && Layouts.ActiveName is null)
			Layouts.SaveActive(_workbench.Tabs.Layout.Capture(), CapturePanelsText());

		_isRestored = true;

		Save();
	}

	// A missing file, a file of another version and a file with damaged text are not failures to open it: the first holds no state and the others
	// hold none that this version reads, so the default layout replaces them.
	private static bool IsOpenFailure(WorkspaceStateReadResult<SampleDockLayout> read)
	{
		return read.Outcome switch
		{
			WorkspaceStateReadOutcome.Missing or WorkspaceStateReadOutcome.Read => false,
			WorkspaceStateReadOutcome.Failed => read.Exception is not JsonException,
			_ => true,
		};
	}

	/// <summary>Writes the state a last time, stops writing it, and answers when the last write ended.</summary>
	/// <remarks>
	/// The close of the workbench closes every tab, so a write after this one would remember an empty layout.
	/// </remarks>
	internal Task SaveAsync()
	{
		KeepSavedLayout();

		Save();

		_isStopped = true;

		return _pending;
	}

	// A saved layout holds its panels as text, so the records of the dock are written as JSON text and read back from it.
	private string CapturePanelsText() =>
		JsonSerializer.Serialize(_dock.CapturePanels(), SampleDockSerialization.Default.IReadOnlyListDockedPanelState);

	private void RestorePanels(string panels) =>
		_dock.RestorePanels(JsonSerializer.Deserialize(panels, SampleDockSerialization.Default.IReadOnlyListDockedPanelState) ?? []);

	private void Save()
	{
		if (!_isRestored || !_mayWrite || _isStopped)
			return;

		var layout = new SampleDockLayout(
			Version: SampleDockLayout.CurrentVersion,
			Editors: _workbench.Tabs.Layout.Capture(),
			Panels: _dock.CapturePanels(),
			Layouts: Layouts.Capture()
		);

		_pending = WriteAsync(_pending, layout);
	}

	private async Task WriteAsync(Task previous, SampleDockLayout layout)
	{
		await previous;

		WorkspaceStateWriteResult result = await _workbench.Files.State.WriteAsync(
			FileName,
			layout,
			SampleDockSerialization.Default.SampleDockLayout
		);

		if (result.Outcome is WorkspaceStateWriteOutcome.Failed or WorkspaceStateWriteOutcome.PublishStateUnknown)
			_workbench.StatusBar.Report($"The layout could not be remembered: {result.Exception?.Message}");
	}

	/// <summary>Saves the arrangement that stands now under a name, and makes it the layout in force.</summary>
	/// <param name="name">The name; a name that a saved layout has replaces that layout.</param>
	internal void SaveLayout(string name)
	{
		_ = Layouts.Save(name, _workbench.Tabs.Layout.Capture(), CapturePanelsText());
		Save();
	}

	/// <summary>
	/// Keeps what the user arranged in the layout in force, and applies another one: a saved layout by its name,
	/// or the default layout.
	/// </summary>
	/// <param name="name">The name of a saved layout, or <see langword="null"/> for the default layout.</param>
	/// <returns><see langword="false"/> when no saved layout has the name, and the layout in force stays.</returns>
	internal bool SwitchLayout(string? name)
	{
		// Choosing the layout in force again restores what was saved, so what stands now is not saved over it.
		if (!string.Equals(name, Layouts.ActiveName, StringComparison.OrdinalIgnoreCase))
			KeepSavedLayout();

		if (!Layouts.TrySwitch(name, out DockingNamedLayout? layout))
			return false;

		Apply(layout);
		Save();

		return true;
	}

	/// <summary>Deletes the saved layout in force, and applies the default layout.</summary>
	/// <returns><see langword="false"/> while the default layout is in force, which cannot be deleted.</returns>
	internal bool DeleteLayout()
	{
		if (Layouts.ActiveName is not { } name || !Layouts.Delete(name))
			return false;

		_ = Layouts.TrySwitch(name: null, out DockingNamedLayout? layout);

		Apply(layout);
		Save();

		return true;
	}

	// A saved layout in force takes what the user arranged since it was applied. The default layout takes nothing, because it is the arrangement the sample
	// started with and a switch back to it is how the user undoes their arrangement.
	private void KeepSavedLayout()
	{
		if (Layouts.ActiveName is not null)
			Layouts.SaveActive(_workbench.Tabs.Layout.Capture(), CapturePanelsText());
	}

	// A layout that the user never saved for the default leaves the arrangement as it stands.
	private void Apply(DockingNamedLayout? layout)
	{
		if (layout is null)
			return;

		try
		{
			SampleLayoutArranger.Arrange(_workbench.Tabs.Layout, layout.Editors);
			RestorePanels(layout.Panels);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_workbench.StatusBar.Report($"The layout could not be applied ({exception.Message}); it stays as it is.");
		}
	}
}
