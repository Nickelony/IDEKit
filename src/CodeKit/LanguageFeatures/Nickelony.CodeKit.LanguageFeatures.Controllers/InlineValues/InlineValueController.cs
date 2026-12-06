using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.InlineValues;

/// <summary>
/// Keeps the inline values of one editor current while a debugger is stopped, from a provider it asks for the lines
/// the editor shows.
/// </summary>
/// <remarks>
/// <para>
/// The controller asks nothing until the host sets <see cref="Context"/>, which describes the stopped debugger. It then asks at once, and again
/// after each edit or scroll settles.
/// </para>
/// <list type="bullet">
/// <item><description>A scroll to lines that an answer for the current text and context, or a request in flight, already covers asks nothing.</description></item>
/// <item><description>An answer that arrives after an edit is dropped, because its offsets describe text that is gone, so the shown values stay until the answer to the newest text arrives.</description></item>
/// <item><description>A request that fails keeps the shown values and logs the failure. An answer of <see langword="null"/> keeps them without a log entry, and an empty answer removes the values of the requested range.</description></item>
/// </list>
/// <para>
/// The text of a value of kind <see cref="InlineValueKind.Text"/> is shown as it is. The controller asks the host's
/// <see cref="InlineValueControllerHooks.EvaluateAsync"/> for the other kinds, one value at a time, and shows <c>name = result</c>.
/// </para>
/// <para>
/// A provider that also implements <see cref="IFeatureRefreshSource"/> makes the controller ask again at once when the provider says its values are stale.
/// </para>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class InlineValueController : IDisposable
{
	[LoggerMessage(EventId = 1160, EventName = "InlineValueRequestFailed", Level = LogLevel.Warning, Message = "The inline value request failed.")]
	private static partial void LogRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1161,
		EventName = "InlineValueHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "An inline value host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1162,
		EventName = "InlineValueEvaluationFailed",
		Level = LogLevel.Warning,
		Message = "The evaluation of an inline value failed."
	)]
	private static partial void LogEvaluationFailed(ILogger logger, Exception? exception);

	private readonly DocumentUri _documentUri;
	private readonly IInlineValueProvider _provider;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<string> _getText;
	private readonly Func<TextRange?> _getVisibleRange;
	private readonly Action<TextRange, IReadOnlyList<ResolvedInlineValue>> _showValues;
	private readonly Func<InlineValue, CancellationToken, Task<string?>>? _evaluateAsync;
	private readonly Action? _detach;
	private readonly ILogger _logger;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();

	// Set once the editor replaced its document: a request must never carry another document's text under the fixed id.
	private bool _isDocumentReplaced;
	private InlineValueContext? _context;

	// Counts the edits, so an answer covers a range only for the text it was asked about.
	private int _textVersion;

	private (TextRange Range, int TextVersion)? _covered;

	// The lines and the text of the request in flight, which a viewport change inside those lines leaves running.
	private (TextRange Range, int TextVersion)? _inFlight;

	/// <param name="documentUri">
	/// The document
	/// whose values the controller shows: the URI that each request carries. The controller serves that one document,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
	/// says.
	/// </param>
	/// <param name="provider">
	/// The provider the controller asks, which also makes the controller ask
	/// again when it implements <see cref="IFeatureRefreshSource"/>.
	/// </param>
	/// <param name="hooks">The editor callbacks; the hook group documents which members are required.</param>
	/// <param name="dispatcher">The dispatcher whose thread the members, the debounce timer and the hooks run on.</param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request, evaluation and hook failures.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/>, <paramref name="provider"/>,
	/// <paramref name="hooks"/> or <paramref name="dispatcher"/> is <see langword="null"/>, or a required hook
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread of <paramref name="dispatcher"/>.
	/// </exception>
	public InlineValueController(
		DocumentUri documentUri,
		IInlineValueProvider provider,
		InlineValueControllerHooks hooks,
		IUiDispatcher dispatcher,
		InlineValueControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(hooks.GetText);
		ArgumentNullException.ThrowIfNull(hooks.GetVisibleRange);
		ArgumentNullException.ThrowIfNull(hooks.ShowValues);

		// The controller shows its values on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		InlineValueControllerOptions resolvedOptions = options ?? InlineValueControllerOptions.Default;

		_documentUri = documentUri;
		_provider = provider;
		_dispatcher = dispatcher;
		_getText = hooks.GetText;
		_getVisibleRange = hooks.GetVisibleRange;
		_showValues = hooks.ShowValues;
		_evaluateAsync = hooks.EvaluateAsync;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;
		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);

		if (provider is IFeatureRefreshSource refreshSource)
			refreshSource.FeatureRefreshRequested += HandleFeatureRefreshRequested;
	}

	/// <summary>
	/// The stopped debugger the values describe, or <see langword="null"/> when no debugger is stopped;
	/// defaults to <see langword="null"/>.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// Setting a context cancels the request in flight and asks at once, and setting <see langword="null"/>
	/// cancels it and removes the shown values. A stopped location that reaches past the end
	/// of the text is clipped to it. Assigning the context that is set does nothing, and assigning after disposal
	/// or after <see cref="HandleDocumentReplaced"/> does nothing.
	/// </remarks>
	public InlineValueContext? Context
	{
		get => _context;
		set
		{
			if (_lifetime.IsDisposed || _isDocumentReplaced || _context == value)
				return;

			_dispatcher.VerifyAccess();

			_context = value;
			_covered = null;

			Supersede();
			_debouncer.Cancel();

			if (value is null)
				ShowNothing();
			else
				_ = RequestAsync();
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

		if (_context is not null)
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
		if (_lifetime.IsDisposed || _isDocumentReplaced || _context is null)
			return;

		_dispatcher.VerifyAccess();

		_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports that the editor shows another document, which retires the controller until it is disposed.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The id of a controller is fixed, so the controller removes the shown values, cancels the request in flight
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
	/// Cancels the request in flight and the scheduled one, and calls <see cref="InlineValueControllerHooks.Detach"/>.
	/// </summary>
	/// <remarks>
	/// No hook other than <see cref="InlineValueControllerHooks.Detach"/> runs after disposal, and the method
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
		if (e.Kind != FeatureRefreshKinds.InlineValues)
			return;

		_dispatcher.Post(() =>
		{
			if (_lifetime.IsDisposed || _isDocumentReplaced || _context is null)
				return;

			_covered = null;
			_inFlight = null;

			_ = RequestAsync();
		});
	}

	private async Task RequestAsync()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || _context is not { } context)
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
					state: new InlineValueRequest(
						documentUri: _documentUri,
						documentText: text,
						range,

						context: context with
						{
							StoppedLocation = Clip(context.StoppedLocation, text.Length),
						}
					),

					computeAsync: ResolveAsync,

					apply: values =>
						_dispatcher.Invoke(() =>
						{
							// A provider that has no answer returns null, so the values on show stay.
							if (values is null || !_lifetime.IsCurrent(generation))
								return;

							_covered = (range, textVersion);
							Show(range, values);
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
			// An edit, a newer request or disposal canceled the request; whatever canceled it owns the shown values.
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

	// Lists the values of the request and turns each into the text to draw, so a canceled request stops before it asks the debugger for the rest.
	private async Task<IReadOnlyList<ResolvedInlineValue>?> ResolveAsync(InlineValueRequest request, CancellationToken cancellationToken)
	{
		IReadOnlyList<InlineValue>? values = await _provider.GetInlineValuesAsync(request, cancellationToken).ConfigureAwait(false);

		if (values is null)
			return null;

		var resolved = new List<ResolvedInlineValue>(values.Count);

		foreach (InlineValue value in values)
		{
			cancellationToken.ThrowIfCancellationRequested();

			// A value that starts outside the requested range belongs to lines the answer does not own, and one that ends outside the text has no source.
			if (
				value.Range.Offset < request.Range.Offset
				|| value.Range.Offset > request.Range.EndOffset
				|| !value.Range.FitsWithin(request.DocumentText.Length)
			)
			{
				continue;
			}

			if (value.Kind == InlineValueKind.Text)
				resolved.Add(new ResolvedInlineValue(value.Range, value.Text));
			else if (await EvaluateAsync(value, cancellationToken).ConfigureAwait(false) is { } result)
				resolved.Add(new ResolvedInlineValue(value.Range, $"{value.Text} = {result}"));
		}

		return resolved;
	}

	// The hook starts on the dispatcher thread, where the host's debugger is reachable, and a failure of it costs only its own value.
	private async Task<string?> EvaluateAsync(InlineValue value, CancellationToken cancellationToken)
	{
		if (_evaluateAsync is not { } evaluateAsync)
			return null;

		Task<string?>? evaluation = null;

		await _dispatcher
			.InvokeAsync(
				() =>
				{
					// The hop waits in the dispatcher's queue, and an edit or a disposal in the meantime canceled the request, so the debugger
					// is not asked for a value that nothing shows.
					if (!cancellationToken.IsCancellationRequested)
						CallbackContainment.TryRun(() => evaluation = evaluateAsync(value, cancellationToken), ReportEvaluationFault);
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		if (evaluation is null)
			return null;

		try
		{
			return await evaluation.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			ReportEvaluationFault(exception);
			return null;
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

	// An answer for the current text and context covers every request inside its range.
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

	private void Show(TextRange range, IReadOnlyList<ResolvedInlineValue> values) =>
		CallbackContainment.TryRun(() => _showValues(range, values), ReportHostCallbackFault);

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);

	private void ReportEvaluationFault(Exception exception) => LogEvaluationFailed(_logger, exception);
}
