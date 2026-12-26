using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>Keeps the saved points of the document histories in step with the files of the documents.</summary>
/// <remarks>
/// <para>
/// A person can type while a file is written or read. A recorder puts that typing into the history at once, but the view
/// publishes it later, so neither the store nor its notice knows of it. The notice of another writer can also come before
/// a view follows, whose recorder then adds the step after the mark. The state of the history is therefore the one of
/// the file only when the store holds the text of the file, and every view shows that text and holds no edit back.
/// Otherwise, the history loses the point, unless the file still holds the text of that point.
/// </para>
/// <para>
/// The coordinator calls the views on its dispatcher, where typing cannot land between the look and the mark. A view with
/// a dispatcher of its own is asked there, and the look counts only when no step came meanwhile.
/// </para>
/// </remarks>
/// <param name="coordinator">The coordinator whose store and views are compared.</param>
/// <param name="reportFault">
/// Receives the exception of a view that could not be asked, or <see langword="null"/> to ignore it.
/// </param>
internal sealed class DocumentSavedPointTracker(IDocumentViewCoordinator coordinator, Action<Exception>? reportFault)
{
	private readonly ConcurrentDictionary<UndoHistory, (DocumentKey Document, long SavedVersion)> _files = [];
	private readonly ConcurrentDictionary<UndoHistory, DocumentSnapshot> _points = [];
	private Task _askingWindows = Task.CompletedTask;

	/// <summary>Follows a document whose first view opened.</summary>
	/// <param name="history">The history of the document.</param>
	/// <param name="snapshot">The snapshot that the view shows.</param>
	/// <param name="isRunning">Whether an undo or a redo opened it.</param>
	internal void FollowOpen(UndoHistory history, DocumentSnapshot snapshot, bool isRunning)
	{
		bool isFirst = !_files.ContainsKey(history);

		// The history can have steps already, such as those of a workspace edit that saved the file while no view showed it.
		Follow(history, snapshot, isRunning);

		// A run on the history can change the text after this notice, and nothing marks a point before it ends.
		if (isFirst && (snapshot.IsDirty || (isRunning && history.IsDirty)))
			history.MarkUnsaved();
	}

	/// <summary>
	/// Follows a change of the text, the id or the file of a document. The history is at its saved point when the document
	/// is clean, and it loses a point that stands for a text which the file does not hold any more.
	/// </summary>
	/// <param name="history">The history of the document.</param>
	/// <param name="snapshot">The snapshot after the change.</param>
	/// <param name="isRunning">
	/// Whether an undo or a redo made the change, so the step is halfway and the state of the history is no point.
	/// </param>
	internal void Follow(UndoHistory history, DocumentSnapshot snapshot, bool isRunning)
	{
		(DocumentKey Document, long SavedVersion) file = FileOf(snapshot);
		bool isOtherFile = _files.TryGetValue(history, out (DocumentKey, long) known) && known != file;

		_files[history] = file;

		if (!snapshot.IsDirty && !isRunning)
			Mark(history, snapshot.DocumentUri);
		else if (isOtherFile)
			Lose(history, snapshot);
	}

	/// <summary>Forgets a history that the tracker removed.</summary>
	internal void Forget(UndoHistory history)
	{
		_ = _files.TryRemove(history, out _);
		_ = _points.TryRemove(history, out _);
	}

	/// <summary>
	/// Finds the format that a document has with another text. A text without a line terminator has no line terminator
	/// style, so it takes the one that the file had with this text, and the document is clean then.
	/// </summary>
	/// <param name="document">The document before the change.</param>
	/// <param name="text">The text that it gets.</param>
	internal TextFileFormat FitFormat(DocumentSnapshot document, string text)
	{
		return
			LineTerminatorDetector.Detect(text) == LineTerminatorStyle.None
			&& _points.Values.FirstOrDefault(point => point.DocumentKey == document.DocumentKey && point.Content == text) is { } file
			? document.FileFormat with { LineTerminatorStyle = file.FileFormat.LineTerminatorStyle }
			: document.FileFormat.WithStyleOf(text);
	}

	/// <summary>Whether the view holds typing back that <see cref="IDocumentPublishingView.PublishPendingEditsAsync"/> publishes.</summary>
	internal bool HoldsTypingBack(IDocumentView view) =>
		view is DocumentTextViewBase textView ? textView.HoldsTypingBack : view is IDocumentPublishingView && !IsElsewhere(view) && IsPublishable(view);

	private static (DocumentKey Document, long SavedVersion) FileOf(DocumentSnapshot snapshot) => (snapshot.DocumentKey, snapshot.SavedVersion);

	private static bool IsElsewhere(IDocumentView view) => view is IDocumentDispatcherView { Dispatcher: { } dispatcher } && !dispatcher.CheckAccess();

	private void Mark(UndoHistory history, DocumentUri documentUri)
	{
		IReadOnlyList<IDocumentView> views = coordinator.GetAttachedViews(documentUri);

		if (views.Any(IsElsewhere))
		{
			_askingWindows = MarkAcrossWindowsAsync(_askingWindows, history, documentUri, views);
			return;
		}

		if (FindShownFile() is not { } file)
		{
			Lose(history, FindSnapshot(documentUri));
			return;
		}

		history.MarkSaved();
		_points[history] = file;

		// Another thread can replace the text and record the step right before the mark, which only a second look shows.
		if (FindShownFile() is null)
			Lose(history, file: null);

		DocumentSnapshot? FindShownFile() =>
			FindSnapshot(documentUri) is { IsDirty: false } found && !views.Any(view => DiffersFrom(found.Content, view)) ? found : null;
	}

	// The file can hold the text of the point still, such as after a rename of the file while the person types, or after the changes were discarded.
	private void Lose(UndoHistory history, DocumentSnapshot? file)
	{
		if (HasPoint(history, file))
			return;

		_ = _points.TryRemove(history, out _);
		history.MarkUnsaved();
	}

	private bool HasPoint(UndoHistory history, DocumentSnapshot? file)
	{
		return file is not null
			&& _points.TryGetValue(history, out DocumentSnapshot? point)
			&& (file.IsDirty ? FileOf(file) == FileOf(point) : file.DocumentKey == point.DocumentKey && file.Content == point.Content);
	}

	// One look after the other, so an older one marks nothing over a newer one. The awaits come back to the dispatcher of the
	// coordinator, which raises the events of the history as it does for every other mark. The history stays free meanwhile,
	// because an edit right after a save has nothing to do with the point.
	private async Task MarkAcrossWindowsAsync(Task previous, UndoHistory history, DocumentUri documentUri, IReadOnlyList<IDocumentView> views)
	{
		await previous.ConfigureAwait(true);

		bool hasChanged = false;
		history.StepChanged += NoteChange;

		try
		{
			DocumentSnapshot? file;

			// A step that came while the windows answered can belong to the text or not, so they are asked again.
			do
			{
				hasChanged = false;
				file = await FindShownFileAsync().ConfigureAwait(true);
			}
			while (file is not null && hasChanged);

			if (file is null)
			{
				Lose(history, FindSnapshot(documentUri));
				return;
			}

			history.MarkSaved();
			_points[history] = file;

			// A step that another thread recorded right before the mark is a part of the point, so the history has no changes beside the other text.
			if (await FindShownFileAsync().ConfigureAwait(true) is null && hasChanged && !history.IsDirty)
				Lose(history, file: null);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			reportFault?.Invoke(exception);
		}
		finally
		{
			history.StepChanged -= NoteChange;
		}

		void NoteChange(object? sender, StepChangedEventArgs e) => hasChanged = true;

		async Task<DocumentSnapshot?> FindShownFileAsync()
		{
			if (FindSnapshot(documentUri) is not { IsDirty: false } file)
				return null;

			foreach (IDocumentView view in views)
			{
				if (await DiffersFromAsync(file.Content, view).ConfigureAwait(true))
					return null;
			}

			return FindSnapshot(documentUri) is { IsDirty: false } last && last.Content == file.Content ? last : null;
		}
	}

	private DocumentSnapshot? FindSnapshot(DocumentUri documentUri) =>
		coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot) ? snapshot : null;

	private async Task<bool> DiffersFromAsync(string text, IDocumentView view)
	{
		if (!IsElsewhere(view))
			return DiffersFrom(text, view);

		try
		{
			return await ((IDocumentDispatcherView)view).Dispatcher.InvokeAsync(() => DiffersFrom(text, view)).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The dispatcher of a window that closed refuses the call, and nobody knows then what the view held.
			reportFault?.Invoke(exception);
			return true;
		}
	}

	private bool IsPublishable(IDocumentView view)
	{
		try
		{
			return view.HasPendingEdits && !view.HasConflict;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			reportFault?.Invoke(exception);
			return false;
		}
	}

	/// <summary>Whether a view holds an edit back, or shows another text because it has not followed the store yet.</summary>
	private bool DiffersFrom(string text, IDocumentView view)
	{
		try
		{
			return view.HasPendingEdits || (view is DocumentTextViewBase textView && textView.SynchronizedText != text);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			reportFault?.Invoke(exception);
			return true;
		}
	}
}
