using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Autosave;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Samples;

/// <summary>
/// Saves the files with unsaved changes as the settings say: when the window loses the focus, after an idle period,
/// and before a close.
/// </summary>
/// <remarks>
/// An autosave saves the text as it is, so it applies none of the on-save settings that a save of the user applies,
/// such as the trailing-whitespace fix, but it stores the bookmarks of the saved files as such a save does. A file that
/// changed on disk since the sample read it stays unsaved and keeps its draft.
/// </remarks>
internal sealed class SampleAutosave : IDisposable
{
	private readonly DocumentAutosaver _autosaver;
	private readonly SampleTabs _tabs;
	private readonly bool _isEnabled;

	/// <param name="documents">The documents the autosaver saves.</param>
	/// <param name="tabs">Holds the panes whose bookmarks follow a saved file.</param>
	/// <param name="settings">Says when to save; the defaults save only on a close that the user confirms.</param>
	/// <param name="statusBar">Receives what an autosave wrote.</param>
	/// <param name="dispatcher">Runs the idle timer and raises the announcement on the UI thread.</param>
	internal SampleAutosave(SampleDocuments documents, SampleTabs tabs, SampleSettings settings, SampleStatusBar statusBar, IUiDispatcher dispatcher)
	{
		_tabs = tabs;
		_isEnabled = settings.AutosaveOnFocusLoss || settings.AutosaveSeconds > 0;

		_autosaver = new DocumentAutosaver(
			documents.Coordinator,
			dispatcher,

			new DocumentAutosaveOptions
			{
				SaveOnFocusLoss = settings.AutosaveOnFocusLoss,
				IdleDelay = settings.AutosaveSeconds > 0 ? TimeSpan.FromSeconds(settings.AutosaveSeconds) : null,
			}
		);

		_autosaver.Autosaved += (_, e) => Announce(e, statusBar);
	}

	private void Announce(AutosavedEventArgs e, SampleStatusBar statusBar)
	{
		DocumentAutosaveResult result = e.Result;

		SaveBookmarks(result);

		if (result.Saved.Count > 0)
		{
			string names = string.Join(", ", result.Saved.Select(saved => SampleDocuments.DisplayNameOf(SampleDocuments.PathOf(saved.DocumentUri))));
			statusBar.Report($"Autosaved {names}");
		}
	}

	/// <summary>Tells the autosaver that the window lost the focus.</summary>
	internal void HandleFocusLost() => _autosaver.HandleFocusLost();

	/// <summary>Saves every file with unsaved changes before a close, when the settings turn autosave on.</summary>
	internal async Task SaveBeforeCloseAsync()
	{
		if (_isEnabled)
			SaveBookmarks(await _autosaver.SaveAllAsync());
	}

	// An edit that moves a bookmarked line raises no change of the bookmarks, so the stored numbers follow every save, as the one of the persister does.
	// An autosave keeps the path of the file, so the panes already show the path that the numbers belong to.
	private void SaveBookmarks(DocumentAutosaveResult result)
	{
		foreach (DocumentSnapshot saved in result.Saved)
			_tabs.Panes.Showing(SampleDocuments.PathOf(saved.DocumentUri)).FirstOrDefault()?.Session.LineStatus.SaveBookmarks();
	}

	public void Dispose() => _autosaver.Dispose();
}
