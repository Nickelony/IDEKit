using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using Nickelony.CodeKit.Documents.Views.Avalonia;
#else
using Nickelony.CodeKit.Documents.Views.Wpf;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Shows the review of an outside write inline in every tab of the document, and ends when the person settled
/// every hunk.
/// </summary>
/// <remarks>
/// A tab that opens while the review is under way gets the marks too, and a tab that closes loses them. The review ends
/// without a decision when no tab shows the document any more, and the document keeps the text it holds.
/// The review finds the tabs of the document by its key, so a rename of the file keeps the marks. Call every member
/// on the UI thread.
/// </remarks>
internal sealed class SampleOutsideReview : IDisposable
{
	private readonly DocumentKey _documentKey;
	private readonly SampleTabs _tabs;
	private readonly Action<string> _report;
	private readonly Dictionary<SamplePane, InlineReviewPresenter> _presenters = [];

	private bool _isDisposed;

	/// <param name="session">The review of the document, which this object disposes.</param>
	/// <param name="documentUri">The document the session reviews, which the session must hold.</param>
	/// <param name="tabs">Holds the panes whose editors show the marks.</param>
	/// <param name="report">Receives a message about a click that decided nothing.</param>
	internal SampleOutsideReview(ChangeReviewSession session, DocumentUri documentUri, SampleTabs tabs, Action<string> report)
	{
		Session = session;

		_documentKey = session.TryGetDocument(documentUri, out ChangeReviewDocument? document)
			? document.DocumentKey
			: throw new ArgumentException($"The review does not hold {documentUri}.", nameof(documentUri));

		_tabs = tabs;
		_report = report;

		_tabs.TabsChanged += HandleTabsChanged;
		Follow();
	}

	/// <summary>Raised when the person settled the last hunk, or when no tab shows the document.</summary>
	internal event EventHandler? Ended;

	internal ChangeReviewSession Session { get; }

	/// <summary>Whether a tab shows the marks of the review.</summary>
	internal bool IsShown => _presenters.Count > 0;

	/// <summary>
	/// Whether the review holds a document under a URI, which is the new URI once the file is renamed.
	/// </summary>
	internal bool HoldsDocument(DocumentUri documentUri) => Session.TryGetDocument(documentUri, out _);

	/// <summary>
	/// The presenter over the editor of a tab, or <see langword="null"/> when the tab shows another document.
	/// </summary>
	internal InlineReviewPresenter? PresenterOf(SamplePane pane) => _presenters.GetValueOrDefault(pane);

	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_tabs.TabsChanged -= HandleTabsChanged;

		foreach (InlineReviewPresenter presenter in _presenters.Values)
			presenter.Dispose();

		_presenters.Clear();
		Session.Dispose();
	}

	// Gives each tab of the document a presenter, and drops the presenter of a tab that is gone.
	private void Follow()
	{
		if (_isDisposed)
			return;

		// The tabs follow a rename at once, and the session names the document by its new URI once it looks at the document again, so the
		// panes are found by the key that both keep.
		SamplePane[] showing = [.. _tabs.Panes.Where(pane => pane.View.DocumentKey == _documentKey)];

		foreach (SamplePane gone in _presenters.Keys.Except(showing).ToList())
		{
			_presenters[gone].Dispose();
			_presenters.Remove(gone);
		}

		foreach (SamplePane pane in showing)
		{
			if (_presenters.ContainsKey(pane))
				continue;

			if (Session.Documents.FirstOrDefault(document => document.DocumentKey == _documentKey) is not { } reviewed)
				continue;

			var presenter = new InlineReviewPresenter(pane.Editor, Session, reviewed.DocumentUri);

			presenter.Resolved += (_, _) => Ended?.Invoke(this, EventArgs.Empty);
			presenter.ReviewActionCompleted += HandleReviewActionCompleted;

			_presenters.Add(pane, presenter);
		}

		if (_presenters.Count == 0)
			Ended?.Invoke(this, EventArgs.Empty);
	}

	private void HandleTabsChanged(object? sender, EventArgs e) => Follow();

	// A click that hit a hunk older than the text, or a document that holds edits it cannot publish, changes nothing, and the person asks again.
	private void HandleReviewActionCompleted(object? sender, ReviewActionCompletedEventArgs e)
	{
		if (!e.Result.Succeeded)
			_report($"The change was not decided: {e.Result.Outcome}. Look at the marks again and retry.");
	}
}
