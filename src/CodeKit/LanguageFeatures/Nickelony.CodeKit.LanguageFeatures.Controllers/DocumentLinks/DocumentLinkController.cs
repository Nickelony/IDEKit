using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentLinks;

/// <summary>
/// Keeps the links of one editor current, from a provider it asks after the document opens and after each edit settles.
/// </summary>
/// <remarks>
/// <para>
/// An answer that arrives after an edit is dropped, because its ranges describe text that is gone, so the shown links stay until the
/// newest answer arrives. A link outside the text of the request is left out of the shown ones. A request that fails keeps the shown links and
/// logs the failure, an answer of <see langword="null"/> keeps them without a log entry, and an empty answer removes them.
/// </para>
/// <para>
/// The host reports each edit through <see cref="HandleTextChanged"/>, which restarts the <see cref="DocumentLinkControllerOptions.DebounceDelay"/>,
/// so typing asks once after the last keystroke. The controller asks once on the dispatcher turn after its creation. <see cref="OpenAsync"/> opens
/// a link the user chose, and resolves its target first when the provider listed none.
/// </para>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class DocumentLinkController : IDisposable
{
	[LoggerMessage(EventId = 1110, EventName = "DocumentLinkRequestFailed", Level = LogLevel.Warning, Message = "The document link request failed.")]
	private static partial void LogRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1111,
		EventName = "DocumentLinkHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "A document link host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	private readonly DocumentUri _documentUri;
	private readonly IDocumentLinkProvider _provider;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<string> _getText;
	private readonly Action<IReadOnlyList<DocumentLink>> _showLinks;
	private readonly Func<DocumentUri, CancellationToken, Task<bool>> _tryOpenAsync;
	private readonly Action? _detach;
	private readonly ILogger _logger;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();

	// Set once the editor replaced its document: a request must never carry another document's text under the fixed id.
	private bool _isDocumentReplaced;

	/// <param name="documentUri">
	/// The document
	/// whose links the controller shows: the URI that each request carries. The controller serves that one document,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
	/// says.
	/// </param>
	/// <param name="provider">
	/// The provider the controller asks, which also resolves a link
	/// when it implements <see cref="IDocumentLinkResolver"/>.
	/// </param>
	/// <param name="hooks">The editor callbacks; the hook group documents which members are required.</param>
	/// <param name="dispatcher">The dispatcher whose thread the members, the debounce timer and the hooks run on.</param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/>, <paramref name="provider"/>,
	/// <paramref name="hooks"/> or <paramref name="dispatcher"/> is <see langword="null"/>, or a required hook
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread of <paramref name="dispatcher"/>.
	/// </exception>
	public DocumentLinkController(
		DocumentUri documentUri,
		IDocumentLinkProvider provider,
		DocumentLinkControllerHooks hooks,
		IUiDispatcher dispatcher,
		DocumentLinkControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(hooks.GetText);
		ArgumentNullException.ThrowIfNull(hooks.ShowLinks);
		ArgumentNullException.ThrowIfNull(hooks.TryOpenAsync);

		// The controller shows its links on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		DocumentLinkControllerOptions resolvedOptions = options ?? DocumentLinkControllerOptions.Default;

		_documentUri = documentUri;
		_provider = provider;
		_dispatcher = dispatcher;
		_getText = hooks.GetText;
		_showLinks = hooks.ShowLinks;
		_tryOpenAsync = hooks.TryOpenAsync;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;
		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);

		dispatcher.Post(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports an edit of the document, which drops the answer in flight and restarts the debounce delay.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// A call after disposal or after <see cref="HandleDocumentReplaced"/> does nothing.
	/// </remarks>
	public void HandleTextChanged()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_dispatcher.VerifyAccess();

		// The request in flight asked about text that is gone, so it is canceled and its answer is dropped.
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports that the editor shows another document, which retires the controller until it is disposed.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The id of a controller is fixed, so the controller removes the shown links, cancels the request in flight
	/// and the scheduled one, and asks and shows nothing more. A call after disposal or a second call does nothing.
	/// </remarks>
	public void HandleDocumentReplaced()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_dispatcher.VerifyAccess();

		_isDocumentReplaced = true;
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();
		_debouncer.Cancel();

		Show([]);
	}

	/// <summary>
	/// Opens the target of a link the user chose through <see cref="DocumentLinkControllerHooks.TryOpenAsync"/>.
	/// </summary>
	/// <param name="link">A link the provider listed.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the resolution and the opening. The resolver and the host hook receive it linked with the controller's
	/// lifetime, so <see cref="Dispose"/> cancels a running resolve and a running host call too.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the host opened the target; <see langword="false"/> when the link has no target,
	/// the host did not open it, the controller was disposed before the host call, or the disposal stopped
	/// the host call.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="link"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the call or while the opening ended; the returned task is canceled.
	/// </exception>
	/// <remarks>
	/// A link without a target is resolved first, when the provider implements <see cref="IDocumentLinkResolver"/>.
	/// The opening works after <see cref="HandleDocumentReplaced"/>, because the target does not depend on the text.
	/// A failure of the provider or the host reaches the caller. A host call that the disposal does not stop returns
	/// its own answer, so the result never denies an opening that happened.
	/// </remarks>
	public async Task<bool> OpenAsync(DocumentLink link, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(link);

		if (_lifetime.IsDisposed)
			return false;

		_dispatcher.VerifyAccess();

		cancellationToken.ThrowIfCancellationRequested();

		using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.LifetimeToken);
		CancellationToken openToken = linkedCancellation.Token;

		try
		{
			DocumentLink resolved =
				link.Target is null && _provider is IDocumentLinkResolver resolver
					? await resolver.ResolveAsync(link, openToken).ConfigureAwait(true)
					: link;

			return resolved.Target is { } target && !_lifetime.IsDisposed && await _tryOpenAsync(target, openToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (_lifetime.IsDisposed && !cancellationToken.IsCancellationRequested)
		{
			// The disposal canceled the resolve or the host call, and the owner that is gone has nothing left to open.
			return false;
		}
	}

	/// <summary>
	/// Cancels the request in flight and the scheduled one, and calls <see cref="DocumentLinkControllerHooks.Detach"/>.
	/// </summary>
	/// <remarks>
	/// No hook other than <see cref="DocumentLinkControllerHooks.Detach"/> runs after disposal, and the method
	/// is idempotent.
	/// </remarks>
	public void Dispose()
	{
		if (_lifetime.IsDisposed)
			return;

		_lifetime.Dispose();
		_debouncer.Dispose();

		if (_detach is { } detach)
			CallbackContainment.TryRun(detach, ReportHostCallbackFault);
	}

	private async Task RequestAsync()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		// The request supersedes the outstanding one before it reads the text, and its generation is taken before the read, so an edit that
		// lands from here on makes this request stale.
		_lifetime.CancelAndInvalidate();
		int generation = _lifetime.AdvanceGeneration();

		if (!CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text) || text is null)
			return;

		bool failureReported = false;

		try
		{
			// The provider's continuation can resume on any thread, so the currency check and the show are one step on the dispatcher.
			await _lifetime
				.RunAsync(
					state: new DocumentLinkRequest(_documentUri, text),
					computeAsync: _provider.GetDocumentLinksAsync,

					apply: links =>
						_dispatcher.Invoke(() =>
						{
							// A provider that has no answer returns null, so the links on show stay.
							if (links is not null && _lifetime.IsCurrent(generation))
								Show([.. links.Where(link => link.Range.FitsWithin(text.Length))]);
						}),

					onFailure: exception =>
					{
						failureReported = true;
						LogRequestFailed(_logger, exception);
					}
				)
				.ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			// An edit, a newer request or disposal canceled the request; whatever canceled it owns the shown links.
		}
		catch (Exception exception)
		{
			if (_lifetime.IsDisposed || failureReported)
				return;

			LogRequestFailed(_logger, exception);
		}
	}

	private void Show(IReadOnlyList<DocumentLink> links) => CallbackContainment.TryRun(() => _showLinks(links), ReportHostCallbackFault);

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);
}
