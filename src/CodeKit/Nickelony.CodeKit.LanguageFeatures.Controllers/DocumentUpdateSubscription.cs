using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers;

/// <summary>Delivers the updates of one document from a push source to a callback on the UI thread, until it is disposed.</summary>
/// <remarks>
/// A source raises its event on any thread and for every document, so the subscription filters by document and posts to the dispatcher.
/// An update posted before disposal and run after it is dropped, so the callback never runs once <see cref="Dispose"/> returned on the UI thread.
/// </remarks>
internal sealed class DocumentUpdateSubscription<TUpdate> : IDisposable
{
	private readonly DocumentUri _documentUri;
	private readonly IEqualityComparer<DocumentUri> _documentUriComparer;
	private readonly IUiDispatcher _dispatcher;
	private readonly Action<TUpdate> _onChanged;

	private Action? _unsubscribe;
	private volatile bool _isDisposed;

	internal DocumentUpdateSubscription(
		DocumentUri documentUri,
		IEqualityComparer<DocumentUri> documentUriComparer,
		IUiDispatcher dispatcher,
		Action<TUpdate> onChanged
	)
	{
		_documentUri = documentUri;
		_documentUriComparer = documentUriComparer;
		_dispatcher = dispatcher;
		_onChanged = onChanged;
	}

	// The handler subscribes before the current items are read, so an update raised between the two is posted after nothing older than it.
	internal void Start(Action unsubscribe, TUpdate current)
	{
		_unsubscribe = unsubscribe;
		Post(current);
	}

	internal void HandleUpdated(DocumentUri documentUri, TUpdate update)
	{
		if (_documentUriComparer.Equals(documentUri, _documentUri))
			Post(update);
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
