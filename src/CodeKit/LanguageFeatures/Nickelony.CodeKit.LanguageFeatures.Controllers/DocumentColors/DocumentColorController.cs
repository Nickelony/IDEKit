using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentColors;

/// <summary>
/// Keeps the colors of one editor current, from a provider it asks after the document opens
/// and after each edit settles.
/// </summary>
/// <remarks>
/// <para>
/// An answer that arrives after an edit is dropped, because its ranges describe text that is gone, so the shown colors stay until the answer to
/// the newest text arrives. A color outside the text of the request is left out of the shown ones. A request that fails keeps the shown colors
/// and logs the failure, an answer of <see langword="null"/> keeps them without a log entry, and an empty answer removes them.
/// </para>
/// <para>
/// <see cref="IsEnabled"/> turns the colors off and on. <see cref="GetPresentationsAsync"/> lists the ways to write a color when
/// <see cref="DocumentColorControllerOptions.PresentationProvider"/> is set or the provider implements
/// <see cref="IColorPresentationProvider"/>, and <see cref="TryApplyPresentation"/> writes the one the user chose.
/// </para>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class DocumentColorController : IDisposable
{
	[LoggerMessage(
		EventId = 1152,
		EventName = "DocumentColorRequestFailed",
		Level = LogLevel.Warning,
		Message = "The document color request failed."
	)]
	private static partial void LogRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1153,
		EventName = "DocumentColorHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "A document color host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	private readonly DocumentUri _documentUri;
	private readonly IDocumentColorProvider _provider;
	private readonly IColorPresentationProvider? _presenter;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<string> _getText;
	private readonly Action<IReadOnlyList<DocumentColor>> _showColors;
	private readonly Action<IReadOnlyList<TextIncrementalEdit>>? _applyEdits;
	private readonly Action? _detach;
	private readonly ILogger _logger;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();

	// Set once the editor replaced its document: a request must never carry another document's text under the fixed id.
	private bool _isDocumentReplaced;
	private bool _isEnabled = true;

	// The text of the answer on show, so a color is presented only while the document still holds the text that the color addresses.
	private string? _shownText;

	// The presentations of the latest query with the text they address, so only one of them is applied, and only to that text.
	private (string Text, IReadOnlyList<ColorPresentation> Presentations)? _presented;

	// Counts the calls of GetPresentationsAsync, so a call that finishes after a newer one started does not replace the newer one's answer.
	private int _presentationCallCount;

	/// <param name="documentUri">
	/// The document
	/// whose colors the controller shows: the URI that each request carries. The controller serves that one document,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
	/// says.
	/// </param>
	/// <param name="provider">
	/// The provider the controller asks, which also presents a color when it implements
	/// <see cref="IColorPresentationProvider"/> and the options name no other presenter.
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
	public DocumentColorController(
		DocumentUri documentUri,
		IDocumentColorProvider provider,
		DocumentColorControllerHooks hooks,
		IUiDispatcher dispatcher,
		DocumentColorControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(hooks.GetText);
		ArgumentNullException.ThrowIfNull(hooks.ShowColors);

		// The controller shows its colors on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		DocumentColorControllerOptions resolvedOptions = options ?? DocumentColorControllerOptions.Default;

		_documentUri = documentUri;
		_provider = provider;
		_presenter = resolvedOptions.PresentationProvider ?? provider as IColorPresentationProvider;
		_dispatcher = dispatcher;
		_getText = hooks.GetText;
		_showColors = hooks.ShowColors;
		_applyEdits = hooks.ApplyEdits;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;
		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);

		dispatcher.Post(() => _ = RequestAsync());
	}

	/// <summary>Whether the controller asks for colors and shows them; defaults to <see langword="true"/>.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// Setting it to <see langword="false"/> cancels the request in flight and removes the shown colors.
	/// Setting it to <see langword="true"/> asks at once. A host binds it to a command, so the user turns the colors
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

			_lifetime.CancelAndInvalidate();
			_lifetime.AdvanceGeneration();
			_debouncer.Cancel();

			if (value)
			{
				_ = RequestAsync();
			}
			else
			{
				_shownText = null;
				_presented = null;

				Show([]);
			}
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

		// The request in flight asked about text that is gone, so it is canceled and its answer is dropped.
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		if (_isEnabled)
			_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports that the editor shows another document, which retires the controller until it is disposed.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The id of a controller is fixed, so the controller removes the shown colors, cancels the request in flight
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

		_shownText = null;
		_presented = null;

		Show([]);
	}

	/// <summary>Lists the ways to write a color that the provider showed.</summary>
	/// <param name="color">A color the provider listed for the text that the document still holds.</param>
	/// <param name="replacement">
	/// The color to write instead of <paramref name="color"/>, or <see langword="null"/> to write the listed
	/// color again.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that can cancel the request. The presenter receives it linked with the controller's lifetime,
	/// so <see cref="Dispose"/> cancels a running presentation request too.
	/// </param>
	/// <returns>
	/// The presentations in the order the presenter prefers, or an empty list when nothing can present colors,
	/// the document changed since the colors on show were listed, or the controller is disposed or retired
	/// before the presenter answers.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the call or while the request ran; the returned task is canceled.
	/// </exception>
	/// <remarks>
	/// A host with a color picker passes the picked color as <paramref name="replacement"/>, so the presentations
	/// write the picked color in place of the text of <paramref name="color"/>. Only the presentations of the latest
	/// call can be applied. The presenter is <see cref="DocumentColorControllerOptions.PresentationProvider"/>
	/// when the options set it, and the provider otherwise, when it implements <see cref="IColorPresentationProvider"/>.
	/// A failure of the presenter reaches the caller.
	/// </remarks>
	public async Task<IReadOnlyList<ColorPresentation>> GetPresentationsAsync(
		DocumentColor color,
		RgbColor? replacement = null,
		CancellationToken cancellationToken = default
	)
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || _presenter is not { } presenter)
			return [];

		_dispatcher.VerifyAccess();

		cancellationToken.ThrowIfCancellationRequested();

		if (
			!CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text)
			|| text is null
			|| !string.Equals(text, _shownText, StringComparison.Ordinal)
			|| !color.Range.FitsWithin(text.Length)
		)
		{
			return [];
		}

		int callNumber = ++_presentationCallCount;

		using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.LifetimeToken);

		IReadOnlyList<ColorPresentation> presentations;

		try
		{
			presentations = await presenter
				.GetColorPresentationsAsync(
					new ColorPresentationRequest(documentUri: _documentUri, documentText: text, range: color.Range, color: replacement ?? color.Color),
					linkedCancellation.Token
				)
				.ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (_lifetime.IsDisposed && !cancellationToken.IsCancellationRequested)
		{
			// The disposal canceled the presenter, and the owner that is gone has nothing left to present.
			return [];
		}

		// A controller that was disposed or retired while the presenter ran can apply none of its presentations, so it offers none.
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return [];

		if (callNumber == _presentationCallCount)
			_presented = (text, presentations);

		return presentations;
	}

	/// <summary>
	/// Writes a presentation into the document through <see cref="DocumentColorControllerHooks.ApplyEdits"/>.
	/// </summary>
	/// <param name="presentation">
	/// A presentation that the latest <see cref="GetPresentationsAsync"/> call returned.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the host applied the edits; <see langword="false"/> when the presentation
	/// is not from the latest call, the document changed since that call, the host supplied no hook, or the controller
	/// is disposed or retired.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	public bool TryApplyPresentation(ColorPresentation presentation)
	{
		ArgumentNullException.ThrowIfNull(presentation);

		if (_lifetime.IsDisposed || _isDocumentReplaced || _applyEdits is not { } apply || _presented is not { } presented)
			return false;

		_dispatcher.VerifyAccess();

		if (
			!presented.Presentations.Contains(presentation)
			|| !CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text)
			|| !string.Equals(text, presented.Text, StringComparison.Ordinal)
		)
		{
			return false;
		}

		IReadOnlyList<TextIncrementalEdit> edits = [presentation.TextEdit, .. presentation.AdditionalTextEdits];

		// The presentation is spent: its edits address text that the applied edits change.
		_presented = null;

		return CallbackContainment.TryRun(() => apply(edits), ReportHostCallbackFault);
	}

	/// <summary>
	/// Cancels the request in flight
	/// and the scheduled one, and calls <see cref="DocumentColorControllerHooks.Detach"/>.
	/// </summary>
	/// <remarks>
	/// No hook other than <see cref="DocumentColorControllerHooks.Detach"/> runs after disposal, and the method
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
		if (_lifetime.IsDisposed || _isDocumentReplaced || !_isEnabled)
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
					state: new DocumentColorRequest(_documentUri, text),
					computeAsync: _provider.GetDocumentColorsAsync,

					apply: colors =>
						_dispatcher.Invoke(() =>
						{
							// A provider that has no answer returns null, so the colors on show stay.
							if (colors is null || !_lifetime.IsCurrent(generation))
								return;

							_shownText = text;
							Show([.. colors.Where(color => color.Range.FitsWithin(text.Length))]);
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
			// An edit, a newer request or disposal canceled the request; whatever canceled it owns the shown colors.
		}
		catch (Exception exception)
		{
			if (_lifetime.IsDisposed || failureReported)
				return;

			LogRequestFailed(_logger, exception);
		}
	}

	private void Show(IReadOnlyList<DocumentColor> colors) => CallbackContainment.TryRun(() => _showColors(colors), ReportHostCallbackFault);

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);
}
