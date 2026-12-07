using System.Globalization;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
using System.Windows.Controls;
using Nickelony.CodeKit.Editor.Wpf.Diff;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows a <see cref="ChangeReviewSession"/> in a <see cref="DiffPanel"/> and lets the user accept or reject each hunk
/// or all of them.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The panel lists the reviewed documents beside a diff of the selected one, with the text before the change
/// on the original side and the text after it on the modified side.
/// </description>
/// </item>
/// <item>
/// <description>
/// The stage icon of a hunk accepts it, and the revert icon rejects it. The document changes in one undo step
/// with whichever of the two its change needs.
/// </description>
/// </item>
/// <item>
/// <description>
/// A change that someone else makes to a reviewed document diffs the review again, and the panel says so.
/// </description>
/// </item>
/// <item>
/// <description>
/// Every action runs through the session, so the panel keeps no state of its own besides the selected document
/// and the texts it shows.
/// </description>
/// </item>
/// <item>
/// <description>
/// The panel follows a decision that was made elsewhere, such as in an inline presenter or by a command, and it awaits
/// on the context of the thread that owns it.
/// </description>
/// </item>
/// <item>
/// <description>
/// A click on a hunk of texts that the session has left behind decides nothing and shows the review again.
/// </description>
/// </item>
/// <item>
/// <description>
/// The panel is a lookless control that creates its <see cref="DiffPanel"/> itself, so a test or a host configures
/// the editors without a template.
/// </description>
/// </item>
/// <item>
/// <description>
/// The default template names these parts: <c>PART_DiffHost</c> (a content presenter that shows the diff panel),
/// <c>PART_DocumentList</c> (a list box), and <c>PART_AcceptAll</c>, <c>PART_RejectAll</c>, <c>PART_Restore</c>,
/// <c>PART_Previous</c> and <c>PART_Next</c> (buttons). A template that lacks a part leaves its behavior off.
/// </description>
/// </item>
/// <item>
/// <description>
/// The state is <see cref="HasSeveralDocuments"/>:
/// a WPF template triggers on it, an Avalonia theme selects <c>:has-several-documents</c>, and a template shows
/// <see cref="StatusText"/> by binding it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The look is a key of <see cref="DocumentViewsResourceKeys"/> or a standard property of the control.
/// </description>
/// </item>
/// <item>
/// <description>
/// The captions, the status sentences and the automation name come from <see cref="Labels"/>, and a change of it
/// applies while the panel is shown.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class ChangeReviewPanel
{
	internal const string AcceptAllPartName = "PART_AcceptAll";
	internal const string RejectAllPartName = "PART_RejectAll";
	internal const string RestorePartName = "PART_Restore";
	internal const string PreviousPartName = "PART_Previous";
	internal const string NextPartName = "PART_Next";
	internal const string DocumentListPartName = "PART_DocumentList";
	internal const string DiffHostPartName = "PART_DiffHost";

	private readonly UiDispatcher _dispatcher;

	private ChangeReviewSession? _session;
	private int _selectedIndex = -1;
	private bool _isUpdatingList;

	// Whether the session was resolved when the panel last looked, so a review that turns resolved raises Resolved once.
	private bool _isSessionResolved;

	// What the panel shows now: the list the session gave, and the document of that list whose texts the diff panel holds.
	private IReadOnlyList<ChangeReviewDocument>? _shownDocuments;
	private ChangeReviewDocument? _shownDocument;

	// What the status line says now, so a change of the labels words it again: the result of the last action, or the message of the exception
	// that the last action threw.
	private ChangeReviewResult? _lastResult;
	private string? _failureMessage;

	/// <summary>Creates a panel that shows no review.</summary>
	public ChangeReviewPanel()
	{
		_dispatcher = UiDispatcher.From(Dispatcher);
		DiffPanel.HunkActionRequested += HandleHunkActionRequested;
	}

	/// <summary>Raised once when the review turns resolved, whatever settled its last pending hunk.</summary>
	/// <remarks>
	/// An action of this panel, a decision made in an <c>InlineReviewPresenter</c> and a command on the session
	/// all raise it, and one decision raises it once. A review that a restore, or an undo in the editor that reopens
	/// a decided hunk, made pending again raises it again when it is resolved again, and a session that is resolved
	/// when it is assigned raises nothing. It is raised on the thread of the panel.
	/// </remarks>
	public event EventHandler? Resolved;

	/// <summary>
	/// The diff panel that shows the selected document, for the host to set the highlighting or the font
	/// of its editors.
	/// </summary>
	public DiffPanel DiffPanel { get; } = new() { IsModifiedReadOnly = true };

	/// <summary>The review the panel shows, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// The panel subscribes to the session and shows its first document with a pending hunk.
	/// The host disposes the session, and the panel follows every change of the session until the host assigns
	/// another review or <see langword="null"/>.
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

			_isSessionResolved = _session?.IsResolved ?? false;

			ShowSession(selectFirstPending: true);
		}
	}

	/// <summary>
	/// The number of times the template was applied, which stays at one while the panel shows other reviews
	/// and other documents.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	/// <summary>
	/// The button that accepts every pending hunk, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal Button? AcceptAllPart { get; private set; }

	/// <summary>
	/// The button that rejects every pending hunk, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal Button? RejectAllPart { get; private set; }

	/// <summary>
	/// The button that restores the texts of the review, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal Button? RestorePart { get; private set; }

	/// <summary>
	/// The button that moves to the previous change, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal Button? PreviousPart { get; private set; }

	/// <summary>
	/// The button that moves to the next change, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal Button? NextPart { get; private set; }

	/// <summary>The list of the reviewed documents, or <see langword="null"/> while the template lacks it.</summary>
	internal ListBox? DocumentListPart { get; private set; }

	/// <summary>The part that shows the diff panel, or <see langword="null"/> while the template lacks it.</summary>
	internal ContentPresenter? DiffHostPart { get; private set; }

	/// <summary>Accepts every pending hunk of every document.</summary>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the next document.</param>
	/// <returns>
	/// A task that completes once the session settled the action and the panel shows the result. It never faults:
	/// a failure shows in <see cref="StatusText"/>, and a canceled token leaves the review as it stands.
	/// </returns>
	public Task AcceptAllAsync(CancellationToken cancellationToken = default) =>
		RunAsync(static (session, token) => session.AcceptAllAsync(token), cancellationToken);

	/// <summary>Rejects every pending hunk of every document.</summary>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the next document.</param>
	/// <returns>
	/// A task that completes once the session settled the action and the panel shows the result. It never faults:
	/// a failure shows in <see cref="StatusText"/>, and a canceled token leaves the review as it stands.
	/// </returns>
	public Task RejectAllAsync(CancellationToken cancellationToken = default) =>
		RunAsync(static (session, token) => session.RejectAllAsync(token), cancellationToken);

	/// <summary>
	/// Gives every document the text it held when the review started or last diffed it again, so the decisions
	/// that changed it are pending again.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the next document.</param>
	/// <returns>
	/// A task that completes once the session settled the action and the panel shows the result. It never faults:
	/// a failure shows in <see cref="StatusText"/>, and a canceled token leaves the review as it stands.
	/// </returns>
	public Task RestoreAsync(CancellationToken cancellationToken = default) =>
		RunAsync(static (session, token) => session.RestoreAsync(token), cancellationToken);

	/// <summary>
	/// Compares the documents with the text the review addressed, and shows the review again when one changed.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the action.</param>
	/// <returns>
	/// A task that completes once the panel shows the result. It never faults: a failure shows in
	/// <see cref="StatusText"/>, and a canceled token leaves the review as it stands.
	/// </returns>
	public Task RefreshAsync(CancellationToken cancellationToken = default) =>
		RunAsync(static (session, token) => session.RefreshAsync(token), cancellationToken);

	private static string NameOf(DocumentUri documentUri) =>
		documentUri.LocalPath is { } path ? System.IO.Path.GetFileName(path) : documentUri.ToString();

	private string DescribeStatus(IReadOnlyList<ChangeReviewDocument> documents, ChangeReviewResult? result)
	{
		ChangeReviewLabels labels = Labels;
		int pending = documents.Sum(document => document.Diff.Hunks.Count);

		string state = labels.NoChangeStatus;

		if (pending > 0)
		{
			int files = documents.Count(document => !document.IsResolved);

			state = string.Format(
				CultureInfo.CurrentCulture,
				labels.PendingSummaryFormat,
				labels.PendingChangesFormat.Format(pending, CultureInfo.CurrentCulture),
				labels.PendingFilesFormat.Format(files, CultureInfo.CurrentCulture)
			);
		}

		string? format = result?.Outcome switch
		{
			ChangeReviewOutcome.Rebased => labels.RebasedStatusFormat,
			ChangeReviewOutcome.Blocked => labels.BlockedStatusFormat,
			ChangeReviewOutcome.Failed => labels.FailedStatusFormat,
			ChangeReviewOutcome.DocumentClosed => labels.DocumentClosedStatusFormat,
			ChangeReviewOutcome.HunkNotFound => labels.HunkNotFoundStatusFormat,
			_ => null,
		};

		return format is null ? state : string.Format(CultureInfo.CurrentCulture, format, state);
	}

	private string DescribeFailure(string message) => string.Format(CultureInfo.CurrentCulture, Labels.ErrorStatusFormat, message);

	// A change of the labels words the restore button and the status line again. The restore button is worded even before a session, because
	// applying the template sets its caption. A panel that never showed a review keeps its empty status.
	private void HandleLabelsChanged()
	{
		UpdateRestore(_shownDocuments ?? []);

		if (_shownDocuments is not { } documents)
			return;

		SetStatusText(_failureMessage is { } message ? DescribeFailure(message) : DescribeStatus(documents, _lastResult));
	}

	private void CountTemplate() => TemplateApplyCount++;

	// A part is wired once and unwired when the template changes, and the panel gives the parts of a new template the state it holds. The diff panel has
	// one parent, so the host of an earlier template lets it go before the new host takes it.
	private void AttachParts(
		Button? acceptAll,
		Button? rejectAll,
		Button? restore,
		Button? previous,
		Button? next,
		ListBox? documents,
		ContentPresenter? diffHost
	)
	{
		DetachParts();

		AcceptAllPart = acceptAll;
		RejectAllPart = rejectAll;
		RestorePart = restore;
		PreviousPart = previous;
		NextPart = next;
		DocumentListPart = documents;
		DiffHostPart = diffHost;

		if (acceptAll is not null)
			acceptAll.Click += HandleAcceptAllClick;

		if (rejectAll is not null)
			rejectAll.Click += HandleRejectAllClick;

		if (restore is not null)
			restore.Click += HandleRestoreClick;

		if (previous is not null)
			previous.Click += HandlePreviousClick;

		if (next is not null)
			next.Click += HandleNextClick;

		if (documents is not null)
			documents.SelectionChanged += HandleListSelectionChanged;

		if (diffHost is not null)
			diffHost.Content = DiffPanel;

		IReadOnlyList<ChangeReviewDocument> shown = _shownDocuments ?? [];

		ApplyDocumentList(shown);
		UpdateRestore(shown);
	}

	private void DetachParts()
	{
		if (AcceptAllPart is not null)
			AcceptAllPart.Click -= HandleAcceptAllClick;

		if (RejectAllPart is not null)
			RejectAllPart.Click -= HandleRejectAllClick;

		if (RestorePart is not null)
			RestorePart.Click -= HandleRestoreClick;

		if (PreviousPart is not null)
			PreviousPart.Click -= HandlePreviousClick;

		if (NextPart is not null)
			NextPart.Click -= HandleNextClick;

		if (DocumentListPart is not null)
			DocumentListPart.SelectionChanged -= HandleListSelectionChanged;

		if (DiffHostPart is not null)
			DiffHostPart.Content = null;
	}

	private void HandleAcceptAllClick(object? sender, EventArgs e) => _ = AcceptAllAsync();

	private void HandleRejectAllClick(object? sender, EventArgs e) => _ = RejectAllAsync();

	private void HandleRestoreClick(object? sender, EventArgs e) => _ = RestoreAsync();

	private void HandlePreviousClick(object? sender, EventArgs e) => DiffPanel.GoToPreviousChange();

	private void HandleNextClick(object? sender, EventArgs e) => DiffPanel.GoToNextChange();

	private void HandleHunkActionRequested(object? sender, HunkActionRequestedEventArgs e)
	{
		// The session applies or drops the hunk, so the panel does not change its own texts.
		e.Handled = true;

		if (_session is not { } session || _shownDocument is not { } shown)
			return;

		// The diff panel computes its own hunks from the texts it shows, so a hunk of older texts must not land on a newer pending hunk that
		// happens to cover the same lines.
		if (!session.TryGetCurrent(shown, out ChangeReviewDocument? current) || !ReferenceEquals(current.Diff, shown.Diff))
		{
			ShowSession(selectFirstPending: false, new ChangeReviewResult(ChangeReviewOutcome.HunkNotFound, shown.DocumentUri));
			return;
		}

		bool accept = e.Action == DiffHunkActionKind.Stage;
		DiffHunk hunk = e.Hunk;
		DocumentUri documentUri = current.DocumentUri;

		_ = RunAsync(
			(target, cancellationToken) =>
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

	private void HandleListSelectionChanged(object? sender, EventArgs e)
	{
		if (_isUpdatingList || DocumentListPart is null)
			return;

		_selectedIndex = DocumentListPart.SelectedIndex;

		ShowSelectedDocument();
	}

	private async Task RunAsync(
		Func<ChangeReviewSession, CancellationToken, Task<ChangeReviewResult>> actionAsync,
		CancellationToken cancellationToken = default
	)
	{
		if (_session is not { } session)
			return;

		try
		{
			ChangeReviewResult result = await actionAsync(session, cancellationToken).ConfigureAwait(true);
			ShowSession(selectFirstPending: false, result);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_failureMessage = exception.Message;

			SetStatusText(DescribeFailure(exception.Message));
		}
	}

	private void ShowSession(bool selectFirstPending, ChangeReviewResult? result = null)
	{
		IReadOnlyList<ChangeReviewDocument> documents = _session?.Documents ?? [];
		int selected = _selectedIndex;

		_shownDocuments = documents;
		_lastResult = result;
		_failureMessage = null;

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

		_selectedIndex = selected;

		ApplyDocumentList(documents);
		SetHasSeveralDocuments(documents.Count > 1);
		UpdateRestore(documents);

		ShowSelectedDocument();
		SetStatusText(DescribeStatus(documents, result));

		RaiseResolvedWhenSettled();
	}

	// A document that closed has left the review, so the others settling it resolves the review. Every way to show the session passes here, so a
	// decision made outside the panel raises the event too, and the flag keeps one decision to one event.
	private void RaiseResolvedWhenSettled()
	{
		bool isResolved = _session?.IsResolved ?? false;
		bool hasTurned = isResolved && !_isSessionResolved;

		_isSessionResolved = isResolved;

		if (hasTurned)
			Resolved?.Invoke(this, EventArgs.Empty);
	}

	// The list part shows the documents and the selection that the panel holds, and the panel keeps both while the template lacks the part.
	private void ApplyDocumentList(IReadOnlyList<ChangeReviewDocument> documents)
	{
		if (DocumentListPart is not { } list)
			return;

		_isUpdatingList = true;

		try
		{
			list.ItemsSource = documents.Select(document => $"{NameOf(document.DocumentUri)} ({document.Diff.Hunks.Count})").ToList();
			list.SelectedIndex = _selectedIndex;
		}
		finally
		{
			_isUpdatingList = false;
		}
	}

	// Restoring gives a document its original text, so it does something only where the document differs from it.
	private void UpdateRestore(IReadOnlyList<ChangeReviewDocument> documents)
	{
		if (RestorePart is not { } restore)
			return;

		restore.IsEnabled = documents.Any(document => !string.Equals(document.InitialText, document.CurrentText, StringComparison.Ordinal));
		restore.Content = documents.Any(document => document.IsApplied) ? Labels.UndoRejectedCaption : Labels.UndoAcceptedCaption;
	}

	private void ShowSelectedDocument()
	{
		int index = _selectedIndex;

		if (_session is not { } session || index < 0 || index >= session.Documents.Count)
		{
			_shownDocument = null;

			DiffPanel.OriginalText = string.Empty;
			DiffPanel.ModifiedText = string.Empty;

			return;
		}

		ChangeReviewDocument document = session.Documents[index];

		_shownDocument = document;

		DiffPanel.OriginalText = document.BeforeText;
		DiffPanel.ModifiedText = document.AfterText;
	}
}
