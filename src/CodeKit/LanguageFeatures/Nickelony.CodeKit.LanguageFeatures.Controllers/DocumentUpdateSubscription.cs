using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers;

/// <summary>
/// Delivers the updates of one document from a push source to a callback on the UI thread, until it is disposed.
/// </summary>
/// <remarks>
/// A source raises its event on any thread and for every document, so the subscription filters by document and posts
/// to the dispatcher. An update posted before disposal and run after it is dropped, so the callback never runs
/// once <see cref="Dispose"/> returned on the UI thread. The current items that <see cref="Start"/> delivers are older
/// than any update that a source raised before it ran, so the subscription drops them in that case.
/// </remarks>
internal sealed class DocumentUpdateSubscription<TUpdate> : IDisposable
{
	private readonly DocumentUri _documentUri;
	private readonly DocumentUriComparer _documentUriComparer;
	private readonly IUiDispatcher _dispatcher;
	private readonly Action<TUpdate> _onChanged;

	// The check of the current items and the post of an update take it together, so an update never lands before the older items.
	private readonly object _postGate = new();

	private Action? _unsubscribe;

	private volatile bool _isDisposed;
	private bool _hasPostedUpdate;

	internal DocumentUpdateSubscription(
		DocumentUri documentUri,
		DocumentUriComparer documentUriComparer,
		IUiDispatcher dispatcher,
		Action<TUpdate> onChanged
	)
	{
		_documentUri = documentUri;
		_documentUriComparer = documentUriComparer;
		_dispatcher = dispatcher;
		_onChanged = onChanged;
	}

	// The handler subscribes before the current items are read, so an update raised between the two is newer than the items, and posting the
	// items after it would let them replace it until the next update.
	internal void Start(Action unsubscribe, TUpdate current)
	{
		_unsubscribe = unsubscribe;

		lock (_postGate)
		{
			if (!_hasPostedUpdate)
				Post(current);
		}
	}

	internal void HandleChanged(DocumentUri documentUri, TUpdate update)
	{
		if (!_documentUriComparer.Equals(documentUri, _documentUri))
			return;

		lock (_postGate)
		{
			_hasPostedUpdate = true;
			Post(update);
		}
	}

	public void Dispose()
	{
		_isDisposed = true;
		Interlocked.Exchange(ref _unsubscribe, null)?.Invoke();
	}

	private void Post(TUpdate update)
	{
		if (_isDisposed)
			return;

		_dispatcher.Post(() =>
		{
			if (!_isDisposed)
				_onChanged(update);
		});
	}
}
