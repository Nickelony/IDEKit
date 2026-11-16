using System.IO;
using Nickelony.Toolkit.WorkspaceState;

namespace Nickelony.Samples;

/// <summary>
/// Remembers the open tabs of the sample folder in the state of the folder,
/// and opens them again when the sample starts.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="RestoreAsync"/> opens the tabs that the state
/// file lists and that still exist, in their order, and activates the remembered one. After <see cref="Start"/>,
/// each change of the tabs writes the state again, and the writes follow the order of the changes. A state file
/// that cannot be read, that has a version this sample does not know, or that lists no tabs or a blank tab,
/// is left as it is and never written over, because a newer version of the sample or a hand edit may have written it.
/// </para>
/// <para>
/// Every member runs on the UI thread, which the tabs require.
/// </para>
/// </remarks>
internal sealed class SampleTabsPersister
{
	private readonly SampleFiles _files;
	private readonly SampleTabs _tabs;
	private readonly SampleStatusBar _statusBar;

	private Task _pending = Task.CompletedTask;

	private bool _mayWrite = true;
	private bool _isStarted;

	/// <param name="files">The folder whose state keeps the tabs.</param>
	/// <param name="tabs">The tabs that the persister opens and remembers.</param>
	/// <param name="statusBar">Receives what could not be read, opened or saved.</param>
	internal SampleTabsPersister(SampleFiles files, SampleTabs tabs, SampleStatusBar statusBar)
	{
		_files = files;
		_tabs = tabs;
		_statusBar = statusBar;
	}

	/// <summary>
	/// Opens the tabs that the state file lists and that still exist, and activates the remembered one.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the folder remembered its tabs, even an empty
	/// list of them; <see langword="false"/> when it has no state file or the state file could not be used,
	/// so the caller opens the starting tabs.
	/// </returns>
	internal async Task<bool> RestoreAsync()
	{
		WorkspaceStateReadResult<SampleTabsState> read = await _files.State.ReadAsync(
			SampleFiles.TabsStateFileName,
			SampleTabsSerialization.Default.SampleTabsState
		);

		switch (read.Outcome)
		{
			case WorkspaceStateReadOutcome.Read when read.Value is { Version: SampleTabsState.CurrentVersion } state && IsWellFormed(state):
				await OpenAsync(state);
				return true;

			case WorkspaceStateReadOutcome.Missing:
				return false;

			default:
				_mayWrite = false;

				_statusBar.Report(
					$"The remembered tabs could not be read ({read.Exception?.Message ?? "unknown version or malformed list of tabs"}); they stay as they are."
				);

				return false;
		}
	}

	// A hand edit can leave a form that decodes and still holds no list of tabs, or a blank entry, which is no workspace key. The file is then
	// treated as unreadable, like one of another version, and never written over.
	private static bool IsWellFormed(SampleTabsState state) => state.Tabs is not null && state.Tabs.All(key => !string.IsNullOrWhiteSpace(key));

	/// <summary>Starts to write the state after each change of the tabs.</summary>
	internal void Start()
	{
		if (_isStarted)
			return;

		_isStarted = true;

		_tabs.TabsChanged += HandleTabsChanged;
		_tabs.ActivePaneChanged += HandleTabsChanged;
	}

	/// <summary>
	/// Writes the state a last time, stops reacting to the tabs and answers the task that completes when the last
	/// write ended.
	/// </summary>
	internal Task StopAsync()
	{
		Save();

		_isStarted = false;

		_tabs.TabsChanged -= HandleTabsChanged;
		_tabs.ActivePaneChanged -= HandleTabsChanged;

		return _pending;
	}

	private void HandleTabsChanged(object? sender, EventArgs e) => Save();

	// The state is captured now, on the UI thread, and written after the writes that came before it, so the file always ends as the last change left it.
	private void Save()
	{
		if (!_isStarted || !_mayWrite)
			return;

		_pending = WriteAsync(_pending, Capture());
	}

	private SampleTabsState Capture()
	{
		StringComparer comparer = _files.State.PathComparison.Comparer;
		List<string> keys = [];

		List<string> pinned = [];

		foreach (SamplePane pane in _tabs.OrderedPanes.Where(pane => !pane.IsUntitled))
		{
			if (!_files.State.TryGetKey(pane.FilePath, out string key) || keys.Contains(key, comparer))
				continue;

			keys.Add(key);

			if (_tabs.TabOf(pane) is { IsPinned: true })
				pinned.Add(key);
		}

		string? active =
			_tabs.ActivePane is { IsUntitled: false } activePane && _files.State.TryGetKey(activePane.FilePath, out string activeKey)
				? activeKey
				: null;

		return new SampleTabsState(Version: SampleTabsState.CurrentVersion, Tabs: keys, active, pinned);
	}

	private async Task WriteAsync(Task previous, SampleTabsState state)
	{
		await previous;

		WorkspaceStateWriteResult result = await _files.State.WriteAsync(
			SampleFiles.TabsStateFileName,
			state,
			SampleTabsSerialization.Default.SampleTabsState
		);

		if (result.Outcome is WorkspaceStateWriteOutcome.Failed or WorkspaceStateWriteOutcome.PublishStateUnknown)
			_statusBar.Report($"The tabs could not be remembered: {result.Exception?.Message}");
	}

	private async Task OpenAsync(SampleTabsState state)
	{
		foreach (string key in state.Tabs)
		{
			if (!_files.State.TryGetFilePath(key, out string path) || !File.Exists(path))
				continue;

			try
			{
				await _tabs.OpenAsync(path, activate: false);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				_statusBar.Report($"{key} could not be reopened: {exception.Message}");
			}
		}

		// The pinned tabs are the first of the strip, so pinning them in the order they were remembered keeps that order.
		foreach (string key in state.Pinned ?? [])
		{
			if (_files.State.TryGetFilePath(key, out string pinnedPath) && _tabs.Panes.Find(pinnedPath) is { } pane && _tabs.TabOf(pane) is { } tab)
				_tabs.Layout.Pin(tab);
		}

		SamplePane? active =
			state.Active is not null && _files.State.TryGetFilePath(state.Active, out string activePath) ? _tabs.Panes.Find(activePath) : null;

		_tabs.ActivePane = active ?? (_tabs.OrderedPanes is [var first, ..] ? first : null);
	}
}
