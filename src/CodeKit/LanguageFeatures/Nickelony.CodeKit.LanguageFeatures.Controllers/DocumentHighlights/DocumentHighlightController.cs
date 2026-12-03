using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;

/// <summary>
/// Keeps the occurrences of the symbol at the caret of one editor current, from a provider it asks
/// once the caret rests.
/// </summary>
/// <remarks>
/// <para>
/// The host reports each caret move through <see cref="HandleCaretMoved"/> and each edit through <see cref="HandleTextChanged"/>, which restart the
/// <see cref="DocumentHighlightControllerOptions.DebounceDelay"/>, so a caret that travels asks once, where it stops. A caret move drops the answer in flight
/// and keeps the shown occurrences only while the caret stays inside one of them, so they follow the caret through the symbol and leave with it.
/// An edit drops the answer in flight and removes the shown occurrences at once, because their ranges address text that is gone.
/// </para>
/// <para>
/// An answer that arrives after a move or an edit is dropped. An occurrence outside the text of the request is left out of the shown ones. A request that fails
/// keeps what is shown and logs the failure. The controller asks once on the dispatcher turn after its creation.
/// </para>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class DocumentHighlightController : IDisposable
{
	[LoggerMessage(
		EventId = 1100,
		EventName = "DocumentHighlightRequestFailed",
		Level = LogLevel.Warning,
		Message = "The document highlight request failed."
	)]
	private static partial void LogRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1101,
		EventName = "DocumentHighlightHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "A document highlight host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	private readonly DocumentUri _documentUri;
	private readonly IDocumentHighlightProvider _provider;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<string> _getText;
	private readonly Func<int> _getCaretOffset;
	private readonly Action<IReadOnlyList<DocumentHighlight>> _showHighlights;
	private readonly Action? _detach;
	private readonly ILogger _logger;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();

	// The occurrences on show, which a caret move compares with the new caret and an edit removes.
	private IReadOnlyList<DocumentHighlight> _shown = [];

	// Set once the editor replaced its document: a request must never carry another document's text under the fixed id.
	private bool _isDocumentReplaced;

	/// <param name="documentUri">
	/// The document whose occurrences
	/// the controller shows: the URI that each request carries. The controller serves that one document,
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
	/// <paramref name="documentUri"/>, <paramref name="provider"/>,
	/// <paramref name="hooks"/> or <paramref name="dispatcher"/> is <see langword="null"/>, or a required hook
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread of <paramref name="dispatcher"/>.
	/// </exception>
	public DocumentHighlightController(
		DocumentUri documentUri,
		IDocumentHighlightProvider provider,
		DocumentHighlightControllerHooks hooks,
		IUiDispatcher dispatcher,
		DocumentHighlightControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(hooks.GetText);
		ArgumentNullException.ThrowIfNull(hooks.GetCaretOffset);
		ArgumentNullException.ThrowIfNull(hooks.ShowHighlights);

		// The controller shows its occurrences on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		DocumentHighlightControllerOptions resolvedOptions = options ?? DocumentHighlightControllerOptions.Default;

		_documentUri = documentUri;
		_provider = provider;
		_dispatcher = dispatcher;
		_getText = hooks.GetText;
		_getCaretOffset = hooks.GetCaretOffset;
		_showHighlights = hooks.ShowHighlights;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;
		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);

		dispatcher.Post(() => _ = RequestAsync());
	}

	/// <summary>Reports a move of the caret, which drops the answer in flight and restarts the debounce delay.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The shown occurrences are removed when the caret left all of them. A call after disposal
	/// or after <see cref="HandleDocumentReplaced"/> does nothing.
	/// </remarks>
	public void HandleCaretMoved()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_dispatcher.VerifyAccess();

		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		if (_shown.Count > 0 && CallbackContainment.TryRun(_getCaretOffset, ReportHostCallbackFault, out int caret) && !IsInsideAShownRange(caret))
			Show([]);

		_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports an edit of the document, which drops the answer in flight, removes the shown occurrences and restarts
	/// the debounce delay.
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

		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		Show([]);

		_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports that the editor shows another document, which retires the controller until it is disposed.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The id of a controller is fixed, so the controller removes the shown occurrences, cancels the request in flight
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
	/// Cancels the request in flight
	/// and the scheduled one, and calls <see cref="DocumentHighlightControllerHooks.Detach"/>.
	/// </summary>
	/// <remarks>
	/// No hook other than <see cref="DocumentHighlightControllerHooks.Detach"/> runs after disposal, and the method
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

		// The request supersedes the outstanding one before it reads the text, and its generation is taken before the read, so a move or an edit
		// that lands from here on makes this request stale.
		_lifetime.CancelAndInvalidate();
		int generation = _lifetime.AdvanceGeneration();

		if (
			!CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text)
			|| text is null
			|| !CallbackContainment.TryRun(_getCaretOffset, ReportHostCallbackFault, out int caret)
		)
		{
			return;
		}

		bool failureReported = false;

		try
		{
			// The provider's continuation can resume on any thread, so the currency check and the show are one step on the dispatcher.
			await _lifetime
				.RunAsync(
					state: new DocumentHighlightRequest(_documentUri, text, Math.Clamp(caret, 0, text.Length)),
					computeAsync: _provider.GetDocumentHighlightsAsync,

					apply: highlights =>
						_dispatcher.Invoke(() =>
						{
							if (_lifetime.IsCurrent(generation))
								Show([.. highlights.Where(highlight => !highlight.Range.IsEmpty && highlight.Range.FitsWithin(text.Length))]);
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
			// A move, an edit, a newer request or disposal canceled the request; whatever canceled it owns the shown occurrences.
		}
		catch (Exception exception)
		{
			if (_lifetime.IsDisposed || failureReported)
				return;

			LogRequestFailed(_logger, exception);
		}
	}

	private bool IsInsideAShownRange(int caret) => _shown.Any(highlight => highlight.Range.Offset <= caret && caret <= highlight.Range.EndOffset);

	private void Show(IReadOnlyList<DocumentHighlight> highlights)
	{
		if (highlights.Count == 0 && _shown.Count == 0)
			return;

		_shown = highlights;

		CallbackContainment.TryRun(() => _showHighlights(highlights), ReportHostCallbackFault);
	}

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);
}
