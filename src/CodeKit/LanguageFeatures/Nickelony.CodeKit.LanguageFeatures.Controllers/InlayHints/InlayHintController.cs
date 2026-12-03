using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.InlayHints;

/// <summary>
/// Keeps the inlay hints of one editor current, from a provider it asks for the lines the editor shows.
/// </summary>
/// <remarks>
/// <para>
/// The controller asks the provider for the hints of the lines on show, once on the dispatcher turn after its creation,
/// and again after each edit or scroll settles.
/// </para>
/// <list type="bullet">
/// <item><description>A scroll to lines that an answer for the current text, or a request in flight, already covers asks nothing.</description></item>
/// <item><description>An answer that arrives after an edit is dropped, because its offsets describe text that is gone, so the shown hints stay until the answer to the newest text arrives.</description></item>
/// <item><description>A hint outside the text of the request is left out.</description></item>
/// <item><description>A request that fails keeps the shown hints and logs the failure. An answer of <see langword="null"/> keeps them without a log entry, and an empty answer removes the hints of the requested range.</description></item>
/// </list>
/// <para>
/// A provider that also implements <see cref="IFeatureRefreshSource"/> makes the controller ask again at once when the provider says its hints
/// are stale. <see cref="IsEnabled"/> turns the hints off and on, and <see cref="ResolveAsync"/> completes the tooltip of a hint the user pointed at.
/// </para>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class InlayHintController : IDisposable
{
	[LoggerMessage(EventId = 1120, EventName = "InlayHintRequestFailed", Level = LogLevel.Warning, Message = "The inlay hint request failed.")]
	private static partial void LogRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1121,
		EventName = "InlayHintHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "An inlay hint host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	private readonly DocumentUri _documentUri;
	private readonly IInlayHintProvider _provider;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<string> _getText;
	private readonly Func<TextRange?> _getVisibleRange;
	private readonly Action<TextRange, IReadOnlyList<InlayHint>> _showHints;
	private readonly Action? _detach;
	private readonly ILogger _logger;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();

	// Set once the editor replaced its document: a request must never carry another document's text under the fixed id.
	private bool _isDocumentReplaced;
	private bool _isEnabled = true;

	// Counts the edits, so an answer covers a range only for the text it was asked about.
	private int _textVersion;

	private (TextRange Range, int TextVersion)? _covered;

	// The lines and the text of the request in flight, which a viewport change inside those lines leaves running.
	private (TextRange Range, int TextVersion)? _inFlight;

	/// <param name="documentUri">
	/// The document
	/// whose hints the controller shows: the URI that each request carries. The controller serves that one document,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
	/// says.
	/// </param>
	/// <param name="provider">
	/// The provider the controller asks, which also resolves a hint when it implements <see cref="IInlayHintResolver"/>
	/// and asks again when it implements <see cref="IFeatureRefreshSource"/>.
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
	public InlayHintController(
		DocumentUri documentUri,
		IInlayHintProvider provider,
		InlayHintControllerHooks hooks,
		IUiDispatcher dispatcher,
		InlayHintControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(hooks.GetText);
		ArgumentNullException.ThrowIfNull(hooks.GetVisibleRange);
		ArgumentNullException.ThrowIfNull(hooks.ShowHints);

		// The controller shows its hints on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		InlayHintControllerOptions resolvedOptions = options ?? InlayHintControllerOptions.Default;

		_documentUri = documentUri;
		_provider = provider;
		_dispatcher = dispatcher;
		_getText = hooks.GetText;
		_getVisibleRange = hooks.GetVisibleRange;
		_showHints = hooks.ShowHints;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;
		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);

		if (provider is IFeatureRefreshSource refreshSource)
			refreshSource.FeatureRefreshRequested += HandleFeatureRefreshRequested;

		dispatcher.Post(() => _ = RequestAsync());
	}

	/// <summary>Whether the controller asks for hints and shows them; defaults to <see langword="true"/>.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// Setting it to <see langword="false"/> cancels the request in flight and removes the shown hints.
	/// Setting it to <see langword="true"/> asks at once. A host binds it to a command, so the user turns hints
	/// off without losing the controller.
	/// </remarks>
	public bool IsEnabled
	{
		get => _isEnabled;
		set
		{
			if (_lifetime.IsDisposed || _isDocumentReplaced || _isEnabled == value)
				return;

			_dispatcher.VerifyAccess();

			_isEnabled = value;
			_covered = null;

			Supersede();
			_debouncer.Cancel();

			if (value)
				_ = RequestAsync();
			else
				ShowNothing();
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

		_textVersion++;
		_covered = null;

		// The request in flight asked about text that is gone, so it is canceled and its answer is dropped.
		Supersede();

		if (_isEnabled)
			_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>Reports that the editor scrolled or resized, which restarts the debounce delay.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The request in flight keeps running when it asks about the lines now on show of the same text;
	/// a request for other lines supersedes it. A call after disposal or after <see cref="HandleDocumentReplaced"/>
	/// does nothing.
	/// </remarks>
	public void HandleViewportChanged()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || !_isEnabled)
			return;

		_dispatcher.VerifyAccess();

		_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports that the editor shows another document, which retires the controller until it is disposed.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The id of a controller is fixed, so the controller removes the shown hints, cancels the request in flight
	/// and the scheduled one, and asks and shows nothing more. A call after disposal or a second call does nothing.
	/// </remarks>
	public void HandleDocumentReplaced()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_dispatcher.VerifyAccess();

		_isDocumentReplaced = true;
		Supersede();
		_debouncer.Cancel();

		ShowNothing();
	}

	/// <summary>
	/// Completes the tooltip of a hint the user pointed at, when the provider
	/// implements <see cref="IInlayHintResolver"/>.
	/// </summary>
	/// <param name="hint">A hint the provider listed.</param>
	/// <param name="cancellationToken">A token that can cancel the resolution.</param>
	/// <returns>
	/// The resolved hint, or <paramref name="hint"/> when it carries a tooltip already, the provider cannot resolve,
	/// or the controller is disposed.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="hint"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A failure of the provider reaches the caller.
	/// </remarks>
	public async Task<InlayHint> ResolveAsync(InlayHint hint, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(hint);

		if (_lifetime.IsDisposed || hint.Tooltip is not null || _provider is not IInlayHintResolver resolver)
			return hint;

		return await resolver.ResolveAsync(hint, cancellationToken).ConfigureAwait(true);
	}

	/// <summary>
	/// Cancels the request in flight and the scheduled one, and calls <see cref="InlayHintControllerHooks.Detach"/>.
	/// </summary>
	/// <remarks>
	/// No hook other than <see cref="InlayHintControllerHooks.Detach"/> runs after disposal, and the method
	/// is idempotent.
	/// </remarks>
	public void Dispose()
	{
		if (_lifetime.IsDisposed)
			return;

		if (_provider is IFeatureRefreshSource refreshSource)
			refreshSource.FeatureRefreshRequested -= HandleFeatureRefreshRequested;

		_lifetime.Dispose();
		_debouncer.Dispose();

		if (_detach is { } detach)
			CallbackContainment.TryRun(detach, ReportHostCallbackFault);
	}

	// The provider raises the event on a thread of its own, so the controller asks on its dispatcher.
	private void HandleFeatureRefreshRequested(object? sender, FeatureRefreshRequestedEventArgs e)
	{
		if (e.Kind != FeatureRefreshKinds.InlayHints)
			return;

		_dispatcher.Post(() =>
		{
			if (_lifetime.IsDisposed || _isDocumentReplaced || !_isEnabled)
				return;

			_covered = null;
			_inFlight = null;

			_ = RequestAsync();
		});
	}

	private async Task RequestAsync()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || !_isEnabled)
			return;

		int textVersion = _textVersion;

		if (!CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text) || text is null)
			return;

		if (!CallbackContainment.TryRun(_getVisibleRange, ReportHostCallbackFault, out TextRange? visible) || visible is not { } shown)
			return;

		// A hook that edited the text armed the request for the new text, so this one asks about text that is gone.
		if (textVersion != _textVersion)
			return;

		TextRange range = Clip(shown, text.Length);

		if (range.IsEmpty || IsCovered(range))
		{
			Supersede();
			return;
		}

		// The request in flight asks about these lines of this text, so a second one would cancel it and ask the same again.
		if (IsRequestInFlight(range))
			return;

		int generation = Supersede();

		_inFlight = (range, textVersion);

		bool failureReported = false;

		try
		{
			// The provider's continuation can resume on any thread, so the currency check and the show are one step on the dispatcher.
			await _lifetime
				.RunAsync(
					state: new InlayHintRequest(_documentUri, text, range),
					computeAsync: _provider.GetInlayHintsAsync,

					apply: hints =>
						_dispatcher.Invoke(() =>
						{
							// A provider that has no answer returns null, so the hints on show stay.
							if (hints is null || !_lifetime.IsCurrent(generation))
								return;

							_covered = (range, textVersion);
							Show(range, [.. hints.Where(hint => hint.Offset <= text.Length)]);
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
			// An edit, a newer request or disposal canceled the request; whatever canceled it owns the shown hints.
		}
		catch (Exception exception)
		{
			if (_lifetime.IsDisposed || failureReported)
				return;

			LogRequestFailed(_logger, exception);
		}
		finally
		{
			// A request that a newer one superseded leaves the record of the newer one alone.
			if (_lifetime.IsCurrent(generation))
				_inFlight = null;
		}
	}

	private static TextRange Clip(TextRange range, int textLength)
	{
		int start = Math.Clamp(range.Offset, 0, textLength);
		int end = Math.Clamp(range.EndOffset, start, textLength);

		return TextRange.FromBounds(start, end);
	}

	// Cancels the request in flight and makes its answer stale, and returns the generation of the request that follows.
	private int Supersede()
	{
		_inFlight = null;
		_lifetime.CancelAndInvalidate();

		return _lifetime.AdvanceGeneration();
	}

	// An answer for the current text covers every request inside its range.
	private bool IsCovered(TextRange range)
	{
		return _covered is { } covered
			&& covered.TextVersion == _textVersion
			&& covered.Range.Offset <= range.Offset
			&& range.EndOffset <= covered.Range.EndOffset;
	}

	private bool IsRequestInFlight(TextRange range)
	{
		return _inFlight is { } inFlight
			&& inFlight.TextVersion == _textVersion
			&& inFlight.Range.Offset <= range.Offset
			&& range.EndOffset <= inFlight.Range.EndOffset;
	}

	private void ShowNothing()
	{
		if (CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text) && text is not null)
			Show(new TextRange(0, text.Length), []);
	}

	private void Show(TextRange range, IReadOnlyList<InlayHint> hints) =>
		CallbackContainment.TryRun(() => _showHints(range, hints), ReportHostCallbackFault);

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);
}
