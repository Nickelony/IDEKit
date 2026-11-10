using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers;

/// <summary>Delivers the updates of one document from a push source to a callback on the UI thread, until it is disposed.</summary>
/// <remarks>
/// A source raises its event on any thread and for every document, so the subscription filters by document and posts to the dispatcher.
/// An update posted before disposal and run after it is dropped, so the callback never runs once <see cref="Dispose"/> returned on the UI thread.
/// </remarks>
internal sealed class DocumentUpdateSubscription<TItem> : IDisposable
{
	private readonly DocumentUri _documentUri;
	private readonly IEqualityComparer<DocumentUri> _documentUriComparer;
	private readonly IUiDispatcher _dispatcher;
	private readonly Action<IReadOnlyList<TItem>> _onChanged;

	private Action? _unsubscribe;
	private volatile bool _isDisposed;

	internal DocumentUpdateSubscription(
		DocumentUri documentUri,
		IEqualityComparer<DocumentUri> documentUriComparer,
		IUiDispatcher dispatcher,
		Action<IReadOnlyList<TItem>> onChanged
	)
	{
		_documentUri = documentUri;
		_documentUriComparer = documentUriComparer;
		_dispatcher = dispatcher;
		_onChanged = onChanged;
	}

	// The handler subscribes before the current items are read, so an update raised between the two is posted after nothing older than it.
	internal void Start(Action unsubscribe, IReadOnlyList<TItem> current)
	{
		_unsubscribe = unsubscribe;
		Post(current);
	}

	internal void HandleUpdated(DocumentUri documentUri, IReadOnlyList<TItem> items)
	{
		if (_documentUriComparer.Equals(documentUri, _documentUri))
			Post(items);
	}

	public void Dispose()
	{
		_isDisposed = true;
		Interlocked.Exchange(ref _unsubscribe, null)?.Invoke();
	}

	private void Post(IReadOnlyList<TItem> items)
	{
		if (_isDisposed)
			return;

		_dispatcher.Post(() =>
		{
			if (!_isDisposed)
				_onChanged(items);
		});
	}
}
