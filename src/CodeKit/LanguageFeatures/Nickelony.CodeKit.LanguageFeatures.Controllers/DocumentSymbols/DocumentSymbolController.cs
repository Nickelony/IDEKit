using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;

/// <summary>
/// Keeps the symbols of one editor's document current, from a provider it asks after the document opens
/// and after each edit settles.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Snapshot"/> holds the last answer, with the line map of the text it was asked about, and <see cref="Changed"/> announces a new
/// one. The features that read the symbols of a document, such as breadcrumbs and sticky scroll, share one controller and so one request. An
/// answer that arrives after an edit is dropped, because its offsets describe text that is gone, so the shown symbols stay until the newest
/// answer arrives. A request that fails keeps them and logs the failure, an answer of <see langword="null"/> keeps them without a log
/// entry, and an empty answer clears them.
/// </para>
/// <para>
/// The host reports each edit through <see cref="HandleTextChanged"/>, which restarts the
/// <see cref="DocumentSymbolControllerOptions.DebounceDelay"/>, so typing asks once after the last keystroke. The controller asks once on the
/// dispatcher turn after its creation, and <see cref="RefreshAsync"/> asks at once.
/// </para>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class DocumentSymbolController : IDisposable
{
	[LoggerMessage(
		EventId = 1070,
		EventName = "DocumentSymbolRequestFailed",
		Level = LogLevel.Warning,
		Message = "The document-symbol request failed."
	)]
	private static partial void LogRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1071,
		EventName = "DocumentSymbolHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "A document-symbol host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	private readonly DocumentUri _documentUri;
	private readonly IDocumentSymbolProvider _provider;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<string> _getText;
	private readonly Action? _detach;
	private readonly ILogger _logger;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();

	// Set once the editor replaced its document: a request must never carry another document's text under the fixed id.
	private bool _isDocumentReplaced;

	// True from the creation until the first published snapshot and from each edit until the next one; HandleDocumentReplaced publishes the
	// empty snapshot and so clears it.
	private bool _isSnapshotStale = true;

	/// <param name="documentUri">
	/// The document
	/// whose symbols the controller tracks: the URI that each request carries. The controller serves that one document,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
	/// says.
	/// </param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <param name="hooks">The editor callbacks; the hook group documents which members are required.</param>
	/// <param name="dispatcher">The dispatcher whose thread the members, the debounce timer and the hooks run on.</param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/>, <paramref name="provider"/> or <paramref name="dispatcher"/>
	/// is <see langword="null"/>, or a required hook is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread of <paramref name="dispatcher"/>.
	/// </exception>
	public DocumentSymbolController(
		DocumentUri documentUri,
		IDocumentSymbolProvider provider,
		DocumentSymbolControllerHooks hooks,
		IUiDispatcher dispatcher,
		DocumentSymbolControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks.GetText);

		// The controller raises its event on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		DocumentSymbolControllerOptions resolvedOptions = options ?? DocumentSymbolControllerOptions.Default;

		_documentUri = documentUri;
		_provider = provider;
		_dispatcher = dispatcher;
		_getText = hooks.GetText;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;
		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);

		Snapshot = DocumentSymbolSnapshot.Empty;

		dispatcher.Post(() => _ = RequestAsync(CancellationToken.None));
	}

	/// <summary>Raised on the dispatcher thread after <see cref="Snapshot"/> changed.</summary>
	public event EventHandler? Changed;

	/// <summary>The last answer, or an empty snapshot while none arrived; read it on the dispatcher thread.</summary>
	public DocumentSymbolSnapshot Snapshot { get; private set; }

	/// <summary>
	/// Whether <see cref="Snapshot"/> answers the text
	/// the editor holds now: <see langword="false"/> until the first answer arrives, and from an edit until the answer
	/// to it.
	/// </summary>
	/// <remarks>
	/// A feature that moves the caret to an offset of the snapshot checks it first,
	/// because the offsets of an older answer address text that is gone. An answer of <see langword="null"/>
	/// and a failed request leave a <see langword="false"/> value as it is until a later request answers with symbols.
	/// <see cref="HandleDocumentReplaced"/> clears <see cref="Snapshot"/> and sets the value to <see langword="true"/>.
	/// </remarks>
	public bool IsSnapshotCurrent => !_isSnapshotStale;

	/// <summary>
	/// Asks the provider now instead of after the debounce delay, and completes when the answer was published or
	/// dropped.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// A task that completes after the request concluded. The answer reaches <see cref="Snapshot"/> and
	/// <see cref="Changed"/> as every answer does, so a panel reads the shared snapshot instead of asking the provider
	/// a second time. A failure is contained and logged instead of faulting the task.
	/// </returns>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the controller's dispatcher thread; the returned task faults.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the call or while the request ran; the returned task is canceled.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The call cancels the scheduled request and supersedes the one in flight, so an answer that was still on its way
	/// can never publish after it. An edit that is reported while the request runs drops its answer, as it drops every
	/// answer, and the request that the edit schedules asks again.
	/// </para>
	/// <para>
	/// Only the cancellation of <paramref name="cancellationToken"/> propagates. A request that a newer request or an
	/// edit superseded, <see cref="HandleDocumentReplaced"/> and the disposal of the controller end the task normally,
	/// as does a call after either of those two.
	/// </para>
	/// <para>
	/// A refresh that its caller cancels while it runs leaves the work that it took over to a request after the
	/// debounce delay, so the snapshot still catches up with the text.
	/// </para>
	/// </remarks>
	public async Task RefreshAsync(CancellationToken cancellationToken = default)
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_dispatcher.VerifyAccess();

		// A token that is canceled before the call leaves the published snapshot and the request in flight as they are.
		cancellationToken.ThrowIfCancellationRequested();

		_debouncer.Cancel();

		try
		{
			await RequestAsync(cancellationToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (!_lifetime.IsDisposed && !_isDocumentReplaced)
		{
			// The refresh took over the scheduled request and the one in flight, and nothing answered the text, so a request after the delay does.
			if (_dispatcher.CheckAccess())
				ArmRequestAfterDelay();
			else
				PostArmRequestAfterDelay();

			throw;
		}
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

		_isSnapshotStale = true;

		// The request in flight asked about text that is gone, so it is canceled and its answer is dropped.
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		_debouncer.Arm(() => _ = RequestAsync(CancellationToken.None));
	}

	/// <summary>
	/// Reports that the editor shows another document, which retires the controller until it is disposed.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The id of a controller is fixed, so the controller clears <see cref="Snapshot"/>, cancels the request in flight
	/// and the scheduled one, and asks nothing more. A call after disposal or a second call does nothing.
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

		Publish(DocumentSymbolSnapshot.Empty);
	}

	/// <summary>
	/// Cancels the request in flight
	/// and the scheduled one, and calls <see cref="DocumentSymbolControllerHooks.Detach"/>.
	/// </summary>
	/// <remarks>
	/// No hook other than <see cref="DocumentSymbolControllerHooks.Detach"/> runs after disposal, and the method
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

	private void PostArmRequestAfterDelay()
	{
		try
		{
			_dispatcher.Post(ArmRequestAfterDelay);
		}
		catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException)
		{
			// A dispatcher that has shut down rejects the post, and the controller has nothing left to arm on it, so the refresh still ends as canceled.
		}
	}

	private void ArmRequestAfterDelay()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_debouncer.Arm(() => _ = RequestAsync(CancellationToken.None));
	}

	private async Task RequestAsync(CancellationToken cancellationToken)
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
			// The provider's continuation can resume on any thread, so the currency check and the publication are one step on the dispatcher.
			RequestOutcome outcome = await _lifetime
				.RunAsync(
					state: new DocumentSymbolRequest(_documentUri, text),
					computeAsync: _provider.GetDocumentSymbolsAsync,

					apply: symbols =>
						_dispatcher.Invoke(() =>
						{
							// A provider that has no answer returns null, so the symbols on show stay.
							if (symbols is not null && _lifetime.IsCurrent(generation))
								Publish(new DocumentSymbolSnapshot(symbols, TextLineMap.Build(text)));
						}),

					onFailure: exception =>
					{
						failureReported = true;
						LogRequestFailed(_logger, exception);
					},

					cancellationToken: cancellationToken
				)
				.ConfigureAwait(true);

			// The lifetime reports a canceled caller token as Canceled, like an edit that canceled the request, which only the token tells apart.
			if (outcome == RequestOutcome.Canceled && !_lifetime.IsDisposed)
				cancellationToken.ThrowIfCancellationRequested();
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// An edit, a newer request or disposal canceled the request; whatever canceled it owns the shown symbols.
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			if (_lifetime.IsDisposed || failureReported)
				return;

			LogRequestFailed(_logger, exception);
		}
	}

	private void Publish(DocumentSymbolSnapshot snapshot)
	{
		Snapshot = snapshot;
		_isSnapshotStale = false;

		CallbackContainment.TryRun(() => Changed?.Invoke(this, EventArgs.Empty), ReportHostCallbackFault);
	}

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);
}
