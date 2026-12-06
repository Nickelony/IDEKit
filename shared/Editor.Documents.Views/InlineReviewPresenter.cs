using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Diff;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows the pending hunks of one document of a <see cref="ChangeReviewSession"/> inside the open editor
/// of that document.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>The editor keeps its text, its caret and its undo history.</description></item>
/// <item>
/// <description>
/// The lines of a hunk that the editor holds are tinted, and the lines that it does not hold stand next
/// to them as a read-only block: above them for an applied change, and after them for a proposal.
/// </description>
/// </item>
/// <item>
/// <description>A gutter shows an accept icon and a reject icon at the first line of each hunk.</description>
/// </item>
/// <item>
/// <description>
/// For an applied change, such as a write of another program, the editor holds the lines the change added,
/// and the block shows the lines it removed.
/// </description>
/// </item>
/// <item>
/// <description>
/// For a proposal, the editor holds the lines the change would replace, and the block shows the lines it would add
/// after them.
/// </description>
/// </item>
/// <item>
/// <description>
/// Accepting or rejecting a hunk runs through the session, so the document changes in one undo step of every view,
/// and the presenter shows the hunks that remain.
/// </description>
/// </item>
/// <item>
/// <description>
/// A typed or undone edit hides the marks. The presenter then asks the session to diff the new text once typing pauses,
/// which publishes the edit of a view that publishes only on request.
/// </description>
/// </item>
/// <item>
/// <description>
/// The presenter finds its document again by the identity that a rename keeps, so the marks stay when the document
/// is renamed.
/// </description>
/// </item>
/// <item>
/// <description>A second presenter over another editor of the same document follows the session too.</description>
/// </item>
/// <item>
/// <description>
/// The presenter belongs to the thread that owns the editor. The host disposes the presenter before the editor
/// and the session.
/// </description>
/// </item>
/// <item>
/// <description>
/// The tints and the icons take the keys of <see cref="EditorResourceKeys"/> that start with <c>DiffPanel</c>,
/// so a switch of the theme variant restyles the marks of an open review.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class InlineReviewPresenter : IDisposable
{
	private const string AcceptIconData = "M 1,5 L 4,8 L 9,1.5 L 7.8,0.6 L 3.9,5.9 L 2.1,4 Z";
	private const string RejectIconData = "M 1.5,0.5 L 5,4 L 8.5,0.5 L 9.5,1.5 L 6,5 L 9.5,8.5 L 8.5,9.5 L 5,6 L 1.5,9.5 L 0.5,8.5 L 4,5 L 0.5,1.5 Z";

	// How long typing pauses before the presenter has the session diff the new text.
	private static readonly TimeSpan s_refreshDebounceDelay = TimeSpan.FromMilliseconds(300);

	private readonly TextEditor _editor;
	private readonly UiDispatcher _dispatcher;
	private readonly ChangeReviewSession _session;
	private readonly ChangeReviewDocument _reviewed;
	private readonly bool _isApplied;
	private readonly DiffHighlightRenderer _highlights;

	private readonly DiffHunkMargin _acceptMargin;
	private readonly DiffHunkMargin _rejectMargin;

	private readonly ReviewBlockGenerator _blocks;

	// The diff the marks show, which a click on a mark must still find in the session.
	private DiffResult? _shownDiff;
	private IDisposable? _refreshTimer;

	private bool _hadHunks;
	private bool _isDisposed;

	/// <summary>Shows a document of a review in its editor.</summary>
	/// <param name="editor">
	/// The editor that holds the text of the document, which the document view keeps in step with the store.
	/// </param>
	/// <param name="documentUri">The document of the review that <paramref name="editor"/> shows.</param>
	/// <param name="session">The review.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The review does not hold <paramref name="documentUri"/>.</exception>
	public InlineReviewPresenter(TextEditor editor, DocumentUri documentUri, ChangeReviewSession session)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(session);

		if (!session.TryGetDocument(documentUri, out ChangeReviewDocument? document))
			throw new ArgumentException($"The review does not hold {documentUri}.", nameof(documentUri));

		_editor = editor;
		_dispatcher = UiDispatcher.From(editor.Dispatcher);
		_session = session;
		_reviewed = document;
		_isApplied = document.IsApplied;

		TextView textView = editor.TextArea.TextView;

		// The editor holds the modified side of an applied change and the original side of a proposal.
		Func<DiffHunk, LineSpan> heldLines = _isApplied ? static hunk => hunk.Modified : static hunk => hunk.Original;

		_highlights = new DiffHighlightRenderer(textView);
		_acceptMargin = new DiffHunkMargin(Geometry.Parse(AcceptIconData), heldLines, hunk => _ = DecideAsync(hunk, accept: true));
		_rejectMargin = new DiffHunkMargin(Geometry.Parse(RejectIconData), heldLines, hunk => _ = DecideAsync(hunk, accept: false));
		_blocks = new ReviewBlockGenerator(editor);

		textView.BackgroundRenderers.Add(_highlights);
		textView.ElementGenerators.Add(_blocks);
		editor.TextArea.LeftMargins.Add(_acceptMargin);
		editor.TextArea.LeftMargins.Add(_rejectMargin);

		_session.DocumentsChanged += HandleDocumentsChanged;
		_session.ReviewedDocumentChanged += HandleReviewedDocumentChanged;
		_editor.Document.TextChanged += HandleTextChanged;

		Update();
	}

	/// <summary>Raised after the user settled the last pending hunk of the document.</summary>
	public event EventHandler? Resolved;

	/// <summary>Raised on the thread of the editor after the action behind a click on an icon ended.</summary>
	public event EventHandler<ReviewActionCompletedEventArgs>? ReviewActionCompleted;

	/// <summary>Removes the marks from the editor and stops following the session.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_refreshTimer?.Dispose();
		_refreshTimer = null;

		_session.DocumentsChanged -= HandleDocumentsChanged;
		_session.ReviewedDocumentChanged -= HandleReviewedDocumentChanged;
		_editor.Document.TextChanged -= HandleTextChanged;

		TextView textView = _editor.TextArea.TextView;

		textView.BackgroundRenderers.Remove(_highlights);
		textView.ElementGenerators.Remove(_blocks);
		_editor.TextArea.LeftMargins.Remove(_acceptMargin);
		_editor.TextArea.LeftMargins.Remove(_rejectMargin);

		textView.Redraw();
	}

	private static List<string> TakeLines(IReadOnlyList<string> lines, LineSpan span)
	{
		var taken = new List<string>(span.Count);

		for (int index = span.Start; index < span.End; index++)
			taken.Add(lines[index]);

		return taken;
	}

	// Shows the hunks of the document when the editor holds the text they were computed for, and hides every mark otherwise.
	private void Update()
	{
		if (_isDisposed)
			return;

		if (FindDocument() is not { } document || !HoldsText(document.CurrentText))
		{
			Clear();
			return;
		}

		DiffResult diff = document.Diff;

		_shownDiff = diff;
		DiffHighlightMap lines = _isApplied ? DiffHighlightMap.ForModified(diff) : DiffHighlightMap.ForOriginal(diff);

		// An empty run marks where the other side has lines, which the block shows in full.
		_highlights.Highlights = DiffHighlightMap.Create([.. lines.LineSpans.Where(span => !span.Lines.IsEmpty)], lines.InlineSpans);

		_acceptMargin.SetHunks(diff.Hunks);
		_rejectMargin.SetHunks(diff.Hunks);

		_blocks.SetBlocks(CreateBlocks(diff));

		bool hasHunks = diff.HasChanges;
		bool settled = _hadHunks && !hasHunks;

		_hadHunks = hasHunks;

		if (settled)
			Resolved?.Invoke(this, EventArgs.Empty);
	}

	private void Clear()
	{
		_shownDiff = null;

		_highlights.Highlights = DiffHighlightMap.Empty;

		_acceptMargin.SetHunks([]);
		_rejectMargin.SetHunks([]);

		_blocks.SetBlocks([]);
	}

	private bool HoldsText(string text) =>
		_editor.Document.TextLength == text.Length && string.Equals(_editor.Document.Text, text, StringComparison.Ordinal);

	private List<ReviewBlock> CreateBlocks(DiffResult diff)
	{
		int lineCount = _editor.Document.LineCount;
		var blocks = new List<ReviewBlock>(diff.Hunks.Count);

		foreach (DiffHunk hunk in diff.Hunks)
		{
			// The lines the editor lacks come first for an applied change, which the editor holds from the first changed line on, and follow the
			// lines the editor holds for a proposal.
			LineSpan lacking = _isApplied ? hunk.Original : hunk.Modified;

			if (lacking.IsEmpty)
				continue;

			IReadOnlyList<string> source = _isApplied ? diff.OriginalLines : diff.ModifiedLines;
			DiffHighlightKind kind = _isApplied ? DiffHighlightKind.Removed : DiffHighlightKind.Added;
			int anchor = _isApplied ? hunk.Modified.Start : hunk.Original.End;

			blocks.Add(
				anchor < lineCount
					? new ReviewBlock(LineIndex: anchor, IsBelow: false, Lines: TakeLines(source, lacking), kind)
					: new ReviewBlock(LineIndex: lineCount - 1, IsBelow: true, Lines: TakeLines(source, lacking), kind)
			);
		}

		return blocks;
	}

	// The review names the document by its current URI, which a rename changes, so the presenter finds it again from the state it started with.
	private ChangeReviewDocument? FindDocument() => _session.TryGetCurrent(_reviewed, out ChangeReviewDocument? current) ? current : null;

	// Awaits on the thread of the editor, which reports the result of a click.
	private async Task DecideAsync(DiffHunk hunk, bool accept)
	{
		ChangeReviewResult result;

		try
		{
			// The marks name hunks of the diff on show. A click that finds another diff in the session decides nothing, and the marks are drawn again.
			if (FindDocument() is not { } document)
			{
				result = new ChangeReviewResult(ChangeReviewOutcome.DocumentNotFound);
			}
			else if (!ReferenceEquals(document.Diff, _shownDiff))
			{
				Update();
				result = new ChangeReviewResult(ChangeReviewOutcome.HunkNotFound, document.DocumentUri);
			}
			else
			{
				Task<ChangeReviewResult> action = accept
					? _session.AcceptHunkAsync(document.DocumentUri, hunk)
					: _session.RejectHunkAsync(document.DocumentUri, hunk);

				result = await action.ConfigureAwait(true);
			}
		}
		catch (ObjectDisposedException)
		{
			// The host disposed the session while the click was in flight, so no review is left to act on.
			return;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			result = new ChangeReviewResult(ChangeReviewOutcome.Failed, FindDocument()?.DocumentUri);
		}

		ReviewActionCompleted?.Invoke(this, new ReviewActionCompletedEventArgs(result));
	}

	private async Task RefreshAsync()
	{
		try
		{
			await _session.RefreshAsync().ConfigureAwait(false);
		}
		catch (ObjectDisposedException)
		{
			// The host disposed the session while the refresh was in flight.
		}
	}

	// A view that publishes only on request never reports the typing to the store, so the presenter has the session look at the document once
	// typing pauses. A view that publishes on its own makes the refresh find nothing to do.
	private void ScheduleRefresh()
	{
		_refreshTimer?.Dispose();
		_refreshTimer = _dispatcher.Schedule(s_refreshDebounceDelay, () => _ = RefreshAsync());
	}

	private void RunOnEditorThread(Action action)
	{
		if (_dispatcher.CheckAccess())
			action();
		else
			_dispatcher.Post(action);
	}

	private void HandleDocumentsChanged(object? sender, EventArgs e) => RunOnEditorThread(Update);

	private void HandleReviewedDocumentChanged(object? sender, ReviewedDocumentChangedEventArgs e) => _ = RefreshAsync();

	private void HandleTextChanged(object? sender, EventArgs e)
	{
		Update();
		ScheduleRefresh();
	}
}
