using System.IO;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using Nickelony.CodeKit.Editor.Avalonia.Navigation;
using Nickelony.CodeKit.Editor.Avalonia.Text;
#else
using Nickelony.CodeKit.Editor.Wpf.Navigation;
using Nickelony.CodeKit.Editor.Wpf.Text;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Keeps the back, forward and last-edit places of the open documents: it reports each editor to one history and begins
/// the steps that the navigation commands carry out.
/// </summary>
/// <remarks>
/// Every member runs on the UI thread. The first view of a document reports its text changes, so a split view
/// of the same document does not move a place twice.
/// </remarks>
internal sealed class SampleNavigationHistory
{
	private readonly NavigationHistory _history = new(new NavigationHistoryOptions { IdentityPolicy = SampleDocuments.IdentityPolicy });
	private readonly Dictionary<SamplePane, NavigationHistoryObserver> _observers = [];

	/// <summary>
	/// Raised after the availability of back, forward, the last edit or the next edit changed, so the commands update
	/// their state.
	/// </summary>
	internal event EventHandler? AvailabilityChanged
	{
		add => _history.AvailabilityChanged += value;
		remove => _history.AvailabilityChanged -= value;
	}

	internal bool CanGoBack => _history.CanGoBack;

	internal bool CanGoForward => _history.CanGoForward;

	internal bool CanGoToPreviousEdit => _history.CanGoToPreviousEdit;

	internal bool CanGoToNextEdit => _history.CanGoToNextEdit;

	/// <summary>
	/// Starts reporting the editor of a pane, which also records the jumps of its go to definition and Ctrl+click.
	/// </summary>
	internal void Attach(SamplePane pane)
	{
		_observers[pane] = new NavigationHistoryObserver(pane.Editor, SampleDocuments.UriOf(pane.FilePath), _history);
		ChooseReporter(pane.FilePath);
	}

	/// <summary>
	/// Stops reporting the editor of a pane, and lets another view of its document report the text changes.
	/// </summary>
	internal void Detach(SamplePane pane)
	{
		if (_observers.Remove(pane, out NavigationHistoryObserver? observer))
			observer.Dispose();

		ChooseReporter(pane.FilePath);
	}

	/// <summary>
	/// Reports the caret of a pane that became the active one, such as one a click on its tab chose, as a place
	/// the user went to.
	/// </summary>
	internal void HandleActivated(SamplePane? pane)
	{
		if (pane is not null)
			Find(pane)?.HandleActivated();
	}

	/// <summary>Moves the places of a document that took another URI, after a rename or a save as.</summary>
	internal void FollowRename(SamplePane pane, string oldDocumentId)
	{
		DocumentUri newDocumentUri = SampleDocuments.UriOf(pane.FilePath);

		_history.HandleDocumentRenamed(SampleDocuments.UriOf(oldDocumentId), newDocumentUri);

		if (_observers.TryGetValue(pane, out NavigationHistoryObserver? observer))
			observer.DocumentUri = newDocumentUri;
	}

	/// <summary>Moves the places of a file or of the files of a folder that the explorer moved.</summary>
	internal void FollowMove(string sourcePath, string destinationPath)
	{
		if (Directory.Exists(destinationPath))
			_history.HandleFolderRenamed(sourcePath, destinationPath);
		else
			_history.HandleDocumentRenamed(SampleDocuments.UriOf(sourcePath), SampleDocuments.UriOf(destinationPath));
	}

	/// <summary>
	/// Drops the places of a document that is gone, such as an untitled document that closed or a file
	/// that could not be opened.
	/// </summary>
	internal void Forget(DocumentUri documentUri) => _history.HandleDocumentDeleted(documentUri);

	/// <summary>Drops the places of a deleted file, or of every file of a deleted folder.</summary>
	internal void ForgetDeleted(string path, bool isFolder)
	{
		if (isFolder)
			_history.HandleFolderDeleted(path);
		else
			_history.HandleDocumentDeleted(SampleDocuments.UriOf(path));
	}

	/// <summary>
	/// Begins a jump from the caret of a pane, for a navigation that opens a place the user did not click on.
	/// </summary>
	/// <returns>
	/// The step to complete once the target is shown, or <see langword="null"/> when nothing is recorded.
	/// </returns>
	internal NavigationStep? BeginJump(SamplePane? origin) =>
		origin is not null && Find(origin) is { } observer ? _history.BeginJump(observer.CaptureLocation()) : null;

	/// <summary>
	/// Goes to the place before the one the caret of a pane is at, and to the next one when a place cannot be shown.
	/// </summary>
	/// <returns><see langword="false"/> when no place is left.</returns>
	internal Task<bool> GoBackAsync(SamplePane pane, Func<NavigationLocation, Task<bool>> tryShowAsync) =>
		NavigateAsync(pane, _history.BeginBack, tryShowAsync);

	/// <summary>Goes to the place that Back came from, and to the next one when a place cannot be shown.</summary>
	/// <returns><see langword="false"/> when no place is left.</returns>
	internal Task<bool> GoForwardAsync(SamplePane pane, Func<NavigationLocation, Task<bool>> tryShowAsync) =>
		NavigateAsync(pane, _history.BeginForward, tryShowAsync);

	/// <summary>Goes to an older edit place, and to the next one when a place cannot be shown.</summary>
	/// <returns><see langword="false"/> when no place is left.</returns>
	internal Task<bool> GoToPreviousEditAsync(SamplePane pane, Func<NavigationLocation, Task<bool>> tryShowAsync) =>
		NavigateAsync(pane, here => _history.BeginPreviousEdit(here, new TextDocumentSnapshot(pane.Editor.Document)), tryShowAsync);

	/// <summary>Goes to a newer edit place, and to the next one when a place cannot be shown.</summary>
	/// <returns><see langword="false"/> when no place is left.</returns>
	internal Task<bool> GoToNextEditAsync(SamplePane pane, Func<NavigationLocation, Task<bool>> tryShowAsync) =>
		NavigateAsync(pane, here => _history.BeginNextEdit(here, new TextDocumentSnapshot(pane.Editor.Document)), tryShowAsync);

	private async Task<bool> NavigateAsync(
		SamplePane pane,
		Func<NavigationLocation, NavigationStep?> begin,
		Func<NavigationLocation, Task<bool>> tryShowAsync
	) =>
		Find(pane) is { } observer
		&& await _history.NavigateAsync(begin, observer.CaptureLocation, (place, _) => tryShowAsync(place));

	private NavigationHistoryObserver? Find(SamplePane pane) => _observers.GetValueOrDefault(pane);

	// The lowest view of a document reports its text changes, because a change that every view reported would move the places once for each.
	private void ChooseReporter(string documentId)
	{
		bool chosen = false;

		IEnumerable<NavigationHistoryObserver> views = _observers
			.Where(entry => SampleDocuments.PathComparer.Equals(entry.Key.FilePath, documentId))
			.OrderBy(entry => entry.Key.Instance)
			.Select(entry => entry.Value);

		foreach (NavigationHistoryObserver observer in views)
		{
			observer.ReportTextChanges = !chosen;
			chosen = true;
		}
	}
}
