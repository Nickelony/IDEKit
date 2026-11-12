using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using Nickelony.CodeKit.Documents.Views.Avalonia;
#else
using Nickelony.CodeKit.Documents.Views.Wpf;
#endif

namespace Nickelony.Samples;

/// <summary>Shows the review of an outside write inline in every tab of the document, and ends when the person settled every hunk.</summary>
/// <remarks>
/// A tab that opens while the review is under way gets the marks too, and a tab that closes loses them. The review ends without a decision
/// when no tab shows the document any more, and the document keeps the text it holds. Call every member on the UI thread.
/// </remarks>
internal sealed class SampleOutsideReview : IDisposable
{
	private readonly DocumentUri _documentUri;
	private readonly SampleTabs _tabs;
	private readonly Action<string> _report;
	private readonly Dictionary<SamplePane, InlineReviewPresenter> _presenters = [];

	private bool _isDisposed;

	/// <param name="session">The review of the document, which this object disposes.</param>
	/// <param name="documentUri">The document the session reviews.</param>
	/// <param name="tabs">Holds the panes whose editors show the marks.</param>
	/// <param name="report">Receives a message about a click that decided nothing.</param>
	internal SampleOutsideReview(ChangeReviewSession session, DocumentUri documentUri, SampleTabs tabs, Action<string> report)
	{
		Session = session;

		_documentUri = documentUri;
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

	/// <summary>The presenter over the editor of a tab, or <see langword="null"/> when the tab shows another document.</summary>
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

		string path = SampleDocuments.PathOf(_documentUri);
		SamplePane[] showing = [.. _tabs.Panes.Showing(path)];

		foreach (SamplePane gone in _presenters.Keys.Except(showing).ToList())
		{
			_presenters[gone].Dispose();
			_presenters.Remove(gone);
		}

		foreach (SamplePane pane in showing)
		{
			if (_presenters.ContainsKey(pane))
				continue;

			var presenter = new InlineReviewPresenter(pane.Editor, Session, _documentUri);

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
