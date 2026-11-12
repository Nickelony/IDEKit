using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Element = Avalonia.Controls.Control;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
using System.Windows;
using System.Windows.Controls;
using Element = System.Windows.UIElement;
using Nickelony.CodeKit.Editor.Wpf.Diff;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIAEDIT

/// <summary>
/// Shows a <see cref="ChangeReviewSession"/> in a <see cref="DiffPanel"/> and lets the person accept or reject each hunk or all of them.
/// </summary>
/// <remarks>
/// <para>
/// The panel lists the reviewed documents beside a diff of the selected one, with the text before the change on the original side and the text
/// after it on the modified side. The stage icon of a hunk accepts it and the revert icon rejects it; the document changes in one undo step
/// with whichever of the two its change needs. A change that someone else makes to a reviewed document diffs the review again, and the panel says so.
/// </para>
/// <para>
/// Every action runs through the session, so the panel keeps no state of its own besides the selected document and the texts it shows.
/// The panel follows a decision that was made elsewhere, such as in an inline presenter or by a command, and it awaits on the context of the thread
/// that owns it. A click on a hunk of texts that the session has left behind decides nothing and shows the review again.
/// </para>
/// </remarks>
public sealed class ChangeReviewPanel : Grid
{
	private readonly DiffPanel _diff = new() { IsModifiedReadOnly = true };
	private readonly ListBox _documents = new();
	private readonly TextBlock _status = new();
	private readonly Button _restore = CreateButton("_Undo accepted");
	private readonly UiDispatcher _dispatcher;

	private ChangeReviewSession? _session;
	private bool _isUpdatingList;

	// What the panel shows now: the list the session gave, and the document of that list whose texts the diff panel holds.
	private IReadOnlyList<ChangeReviewDocument>? _shownDocuments;
	private ChangeReviewDocument? _shownDocument;

	/// <summary>Creates a panel that shows no review.</summary>
	public ChangeReviewPanel()
	{
		_dispatcher = UiDispatcher.From(Dispatcher);

		RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
		RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.0, GridUnitType.Star) });
		ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

		StackPanel toolbar = CreateToolbar();

		SetRow(toolbar, 0);
		SetColumn(toolbar, 0);
		SetColumnSpan(toolbar, 2);

		SetRow(_documents, 1);
		SetColumn(_documents, 0);

		SetRow(_diff, 1);
		SetColumn(_diff, 1);

		_documents.MinWidth = 160.0;

		_documents.SelectionChanged += (_, _) => HandleSelectionChanged();
		_diff.HunkActionRequested += HandleHunkActionRequested;

		Children.Add(toolbar);
		Children.Add(_documents);
		Children.Add(_diff);
	}

	/// <summary>Raised after the person settled the last pending hunk of the review.</summary>
	public event EventHandler? Resolved;

	/// <summary>The diff panel that shows the selected document, for the host to set the highlighting or the font of its editors.</summary>
	public DiffPanel DiffPanel => _diff;

	/// <summary>The review the panel shows, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// The panel subscribes to the session and shows its first document with a pending hunk. The host disposes the session, and the panel follows
	/// every change of the session until the host assigns another review or <see langword="null"/>.
	/// </remarks>
	public ChangeReviewSession? Session
	{
		get => _session;
		set
		{
			if (ReferenceEquals(_session, value))
				return;

			if (_session is not null)
			{
				_session.ReviewedDocumentChanged -= HandleReviewedDocumentChanged;
				_session.DocumentsChanged -= HandleDocumentsChanged;
			}

			_session = value;

			if (_session is not null)
			{
				_session.ReviewedDocumentChanged += HandleReviewedDocumentChanged;
				_session.DocumentsChanged += HandleDocumentsChanged;
			}

			ShowSession(selectFirstPending: true);
		}
	}

	/// <summary>The status line the panel shows beside the buttons.</summary>
	internal string StatusText => _status.Text ?? string.Empty;

	/// <summary>Accepts every pending hunk of every document.</summary>
	/// <returns>A task that completes once the session settled the action and the panel shows the result.</returns>
	public Task AcceptAllAsync() => RunAsync(static (session, cancellationToken) => session.AcceptAllAsync(cancellationToken));

	/// <summary>Rejects every pending hunk of every document.</summary>
	/// <returns>A task that completes once the session settled the action and the panel shows the result.</returns>
	public Task RejectAllAsync() => RunAsync(static (session, cancellationToken) => session.RejectAllAsync(cancellationToken));

	/// <summary>
	/// Gives every document the text it held when the review started or last diffed it again, so the decisions that changed it are pending again.
	/// </summary>
	/// <returns>A task that completes once the session settled the action and the panel shows the result.</returns>
	public Task RestoreAsync() => RunAsync(static (session, cancellationToken) => session.RestoreAsync(cancellationToken));

	/// <summary>Compares the documents with the text the review addressed, and shows the review again when one changed.</summary>
	/// <returns>A task that completes once the panel shows the result.</returns>
	public Task RefreshAsync() => RunAsync(static (session, cancellationToken) => session.RefreshAsync(cancellationToken));

	private static Button CreateButton(string caption)
	{
		return new()
		{
			Content = caption,
			Padding = new Thickness(left: 10, top: 2, right: 10, bottom: 2),
			Margin = new Thickness(left: 0, top: 0, right: 6, bottom: 0),
		};
	}

	private static string NameOf(DocumentUri documentUri) =>
		documentUri.LocalPath is { } path ? System.IO.Path.GetFileName(path) : documentUri.ToString();

	private static void SetVisible(Element element, bool isVisible) =>
#if AVALONIAEDIT
		element.IsVisible = isVisible;
#else
		element.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
#endif

	private StackPanel CreateToolbar()
	{
		var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };

		Button acceptAll = CreateButton("_Accept all");
		Button rejectAll = CreateButton("_Reject all");
		Button previous = CreateButton("_Previous change");
		Button next = CreateButton("_Next change");

		acceptAll.Click += (_, _) => _ = AcceptAllAsync();
		rejectAll.Click += (_, _) => _ = RejectAllAsync();
		_restore.Click += (_, _) => _ = RestoreAsync();
		previous.Click += (_, _) => _diff.GoToPreviousChange();
		next.Click += (_, _) => _diff.GoToNextChange();

		_status.VerticalAlignment = VerticalAlignment.Center;

		toolbar.Children.Add(acceptAll);
		toolbar.Children.Add(rejectAll);
		toolbar.Children.Add(_restore);
		toolbar.Children.Add(previous);
		toolbar.Children.Add(next);
		toolbar.Children.Add(_status);

		return toolbar;
	}

	private void HandleHunkActionRequested(object? sender, HunkActionRequestedEventArgs e)
	{
		// The session applies or drops the hunk, so the panel does not change its own texts.
		e.Handled = true;

		if (_session is not { } session || _shownDocument is not { } shown)
			return;

		// The diff panel computes its own hunks from the texts it shows, so a hunk of older texts must not land on a newer pending hunk that
		// happens to cover the same lines.
		if (session.Documents.FirstOrDefault(document => document.DocumentKey == shown.DocumentKey) is not { } current || !ReferenceEquals(current.Diff, shown.Diff))
		{
			ShowSession(selectFirstPending: false, new ChangeReviewResult(ChangeReviewOutcome.UnknownHunk, shown.DocumentUri));
			return;
		}

		bool accept = e.Action == DiffHunkActionKind.Stage;
		DiffHunk hunk = e.Hunk;
		DocumentUri documentUri = current.DocumentUri;

		_ = RunAsync((target, cancellationToken) =>
			accept ? target.AcceptHunkAsync(documentUri, hunk, cancellationToken) : target.RejectHunkAsync(documentUri, hunk, cancellationToken)
		);
	}

	private void HandleReviewedDocumentChanged(object? sender, ReviewedDocumentChangedEventArgs e) => _ = RefreshAsync();

	// A decision made outside the panel, such as in an inline presenter or by a command, leaves the panel showing older texts.
	private void HandleDocumentsChanged(object? sender, EventArgs e)
	{
		void Show()
		{
			if (_session is { } session && !ReferenceEquals(session.Documents, _shownDocuments))
				ShowSession(selectFirstPending: false);
		}

		if (_dispatcher.CheckAccess())
			Show();
		else
			_dispatcher.Post(Show);
	}

	private void HandleSelectionChanged()
	{
		if (!_isUpdatingList)
			ShowSelectedDocument();
	}

	private async Task RunAsync(Func<ChangeReviewSession, CancellationToken, Task<ChangeReviewResult>> action)
	{
		if (_session is not { } session)
			return;

		try
		{
			ChangeReviewResult result = await action(session, CancellationToken.None).ConfigureAwait(true);

			ShowSession(selectFirstPending: false, result);

			// A document that closed has left the review, so the others settling it resolves the review.
			if (result.Outcome is ChangeReviewOutcome.Completed or ChangeReviewOutcome.DocumentClosed && session.IsResolved)
				Resolved?.Invoke(this, EventArgs.Empty);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_status.Text = $"The review failed: {exception.Message}";
		}
	}

	private void ShowSession(bool selectFirstPending, ChangeReviewResult? result = null)
	{
		IReadOnlyList<ChangeReviewDocument> documents = _session?.Documents ?? [];
		int selected = _documents.SelectedIndex;

		_shownDocuments = documents;

		if (selectFirstPending || selected < 0 || selected >= documents.Count)
		{
			int first = -1;

			for (int index = 0; index < documents.Count && first < 0; index++)
			{
				if (!documents[index].IsResolved)
					first = index;
			}

			selected = first >= 0 ? first : Math.Min(0, documents.Count - 1);
		}

		_isUpdatingList = true;

		try
		{
			_documents.ItemsSource = documents.Select(document => $"{NameOf(document.DocumentUri)} ({document.Diff.Hunks.Count})").ToList();
			_documents.SelectedIndex = selected;
		}
		finally
		{
			_isUpdatingList = false;
		}

		SetVisible(_documents, documents.Count > 1);

		// Restoring gives a document its original text, so it does something only where the document differs from it.
		_restore.IsEnabled = documents.Any(document => !string.Equals(document.OriginalText, document.CurrentText, StringComparison.Ordinal));
		_restore.Content = documents.Any(document => document.IsApplied) ? "_Undo rejected" : "_Undo accepted";

		ShowSelectedDocument();
		_status.Text = DescribeStatus(documents, result);
	}

	private void ShowSelectedDocument()
	{
		int index = _documents.SelectedIndex;

		if (_session is not { } session || index < 0 || index >= session.Documents.Count)
		{
			_shownDocument = null;

			_diff.OriginalText = string.Empty;
			_diff.ModifiedText = string.Empty;

			return;
		}

		ChangeReviewDocument document = session.Documents[index];

		_shownDocument = document;

		_diff.OriginalText = document.BeforeText;
		_diff.ModifiedText = document.AfterText;
	}

	private static string DescribeStatus(IReadOnlyList<ChangeReviewDocument> documents, ChangeReviewResult? result)
	{
		int pending = documents.Sum(document => document.Diff.Hunks.Count);

		string state = pending == 0 ? "No change is left to review." : $"{pending} change(s) to review in {documents.Count(document => !document.IsResolved)} file(s).";

		return result?.Outcome switch
		{
			ChangeReviewOutcome.Rebased => $"A file changed, so the review was recomputed. {state}",
			ChangeReviewOutcome.Blocked => $"A file has edits that are not published yet, so nothing changed. {state}",
			ChangeReviewOutcome.Failed => $"The store refused the change. {state}",
			ChangeReviewOutcome.DocumentClosed => $"A file was closed, so it left the review. {state}",
			ChangeReviewOutcome.UnknownHunk => $"That change was already settled. {state}",
			_ => state,
		};
	}
}
