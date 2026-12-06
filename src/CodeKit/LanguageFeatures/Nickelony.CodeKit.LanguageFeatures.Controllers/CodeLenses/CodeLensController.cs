using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeLenses;

/// <summary>
/// Keeps the code lenses of one editor current, from a provider it asks after the document opens
/// and after each edit settles.
/// </summary>
/// <remarks>
/// <para>
/// An answer that arrives after an edit is dropped, because its ranges describe text that is gone, so the shown lenses stay until the answer to
/// the newest text arrives. A lens outside the text of the request is left out of the shown ones. A request that fails keeps the shown lenses and
/// logs the failure, an answer of <see langword="null"/> keeps them without a log entry, and an empty answer removes them.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A lens that the provider lists without text is resolved when the provider implements <see cref="ICodeLensResolver"/>, but only while
/// its line is among the lines the editor shows, a few at a time, so a long document costs no resolve call for the lenses that nobody sees.
/// </description>
/// </item>
/// <item>
/// <description>The controller shows the list again after a batch of lenses gained their text.</description>
/// </item>
/// <item>
/// <description>
/// A provider that also implements <see cref="IFeatureRefreshSource"/> makes the controller ask again at once when the provider says its
/// lenses are stale.
/// </description>
/// </item>
/// <item>
/// <description><see cref="RunAsync"/> runs the command of a lens the user chose, resolving it first when it has no text.</description>
/// </item>
/// <item>
/// <description><see cref="IsEnabled"/> turns the lenses off and on without losing the controller.</description>
/// </item>
/// </list>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class CodeLensController : IDisposable
{
	[LoggerMessage(EventId = 1130, EventName = "CodeLensRequestFailed", Level = LogLevel.Warning, Message = "The code lens request failed.")]
	private static partial void LogRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(EventId = 1131, EventName = "CodeLensHostCallbackFailed", Level = LogLevel.Warning, Message = "A code lens host callback failed.")]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	[LoggerMessage(EventId = 1132, EventName = "CodeLensResolveFailed", Level = LogLevel.Warning, Message = "Resolving a code lens failed.")]
	private static partial void LogResolveFailed(ILogger logger, Exception? exception);

	private readonly DocumentUri _documentUri;
	private readonly ICodeLensProvider _provider;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<string> _getText;
	private readonly Func<TextRange?> _getVisibleRange;
	private readonly Action<IReadOnlyList<CodeLens>> _showLenses;
	private readonly Func<CodeActionCommand, CancellationToken, Task<bool>> _tryRunAsync;
	private readonly Action? _detach;
	private readonly ILogger _logger;
	private readonly int _maxConcurrentResolves;

	private readonly DispatcherDebouncer _debouncer;
	private readonly DispatcherDebouncer _viewportDebouncer;

	private readonly RequestLifetime _lifetime = new();

	// The token of the resolve calls of the latest request, which an edit or a newer request cancels so a resolve call that nothing will show stops.
	private CancellationTokenSource? _resolveCancellation;

	// The lenses of the latest answer and what is left to resolve of them; an edit makes it stale, and the next answer replaces it.
	private LensList? _list;

	// Set once the editor replaced its document: a request must never carry another document's text under the fixed id.
	private bool _isDocumentReplaced;
	private bool _isEnabled = true;

	/// <param name="documentUri">
	/// The document
	/// whose lenses the controller shows: the URI that each request carries. The controller serves that one document,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
	/// says.
	/// </param>
	/// <param name="provider">
	/// The provider the controller asks, which also resolves a lens when it implements <see cref="ICodeLensResolver"/>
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
	public CodeLensController(
		DocumentUri documentUri,
		ICodeLensProvider provider,
		CodeLensControllerHooks hooks,
		IUiDispatcher dispatcher,
		CodeLensControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(hooks.GetText);
		ArgumentNullException.ThrowIfNull(hooks.GetVisibleRange);
		ArgumentNullException.ThrowIfNull(hooks.ShowLenses);
		ArgumentNullException.ThrowIfNull(hooks.TryRunAsync);

		// The controller shows its lenses on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		CodeLensControllerOptions resolvedOptions = options ?? CodeLensControllerOptions.Default;

		_documentUri = documentUri;
		_provider = provider;
		_dispatcher = dispatcher;
		_getText = hooks.GetText;
		_getVisibleRange = hooks.GetVisibleRange;
		_showLenses = hooks.ShowLenses;
		_tryRunAsync = hooks.TryRunAsync;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;
		_maxConcurrentResolves = resolvedOptions.MaxConcurrentResolves;
		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);
		_viewportDebouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);

		if (provider is IFeatureRefreshSource refreshSource)
			refreshSource.FeatureRefreshRequested += HandleFeatureRefreshRequested;

		dispatcher.Post(() => _ = RequestAsync());
	}

	/// <summary>Whether the controller asks for lenses and shows them; defaults to <see langword="true"/>.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// Setting it to <see langword="false"/> cancels the request in flight and the resolve calls,
	/// and removes the shown lenses. Setting it to <see langword="true"/> asks at once. A host binds it to a command,
	/// so the user turns the lenses off without losing the controller. <see cref="RunAsync"/> keeps working
	/// while they are off.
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

			CancelResolveCalls();
			_viewportDebouncer.Cancel();
			_lifetime.CancelAndInvalidate();
			_lifetime.AdvanceGeneration();
			_debouncer.Cancel();

			_list = null;

			if (value)
				_ = RequestAsync();
			else
				Show([]);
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
		CancelResolveCalls();
		_viewportDebouncer.Cancel();
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		if (_isEnabled)
			_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports that the editor scrolled or resized, which restarts the debounce delay of the resolve calls.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// After the delay the controller resolves the lenses without text that the editor shows
	/// now and has not asked about yet; a lens that scrolled out of view keeps the resolve call that was already sent.
	/// A call after disposal or after <see cref="HandleDocumentReplaced"/> does nothing.
	/// </remarks>
	public void HandleViewportChanged()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || !_isEnabled)
			return;

		_dispatcher.VerifyAccess();

		_viewportDebouncer.Arm(ResolveVisibleLenses);
	}

	/// <summary>
	/// Reports that the editor shows another document, which retires the controller until it is disposed.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The id of a controller is fixed, so the controller removes the shown lenses, cancels the request in flight
	/// and the scheduled one, and asks and shows nothing more. A call after disposal or a second call does nothing.
	/// </remarks>
	public void HandleDocumentReplaced()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_dispatcher.VerifyAccess();

		_isDocumentReplaced = true;
		CancelResolveCalls();
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		_debouncer.Cancel();
		_viewportDebouncer.Cancel();

		Show([]);
	}

	/// <summary>
	/// Runs the command of a lens the user chose through <see cref="CodeLensControllerHooks.TryRunAsync"/>.
	/// </summary>
	/// <param name="lens">A lens the provider listed.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the resolution and the run. The resolver and the host hook receive it linked with the controller's
	/// lifetime, so <see cref="Dispose"/> cancels a running resolve and a running host call too.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the host ran the command; <see langword="false"/> when the lens has no command,
	/// the host did not run it, the controller was disposed before the host call, or the disposal stopped
	/// the host call.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="lens"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the call or while the run ended; the returned task is canceled.
	/// </exception>
	/// <remarks>
	/// A lens without text is resolved first, when the provider implements <see cref="ICodeLensResolver"/>.
	/// The run works after <see cref="HandleDocumentReplaced"/>, because the command does not depend on the text.
	/// A failure of the provider or the host reaches the caller. A host call that the disposal does not stop returns
	/// its own answer, so the result never denies a run that happened.
	/// </remarks>
	public async Task<bool> RunAsync(CodeLens lens, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lens);

		if (_lifetime.IsDisposed)
			return false;

		_dispatcher.VerifyAccess();

		cancellationToken.ThrowIfCancellationRequested();

		using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.LifetimeToken);
		CancellationToken runToken = linkedCancellation.Token;

		try
		{
			CodeLens resolved =
				lens.Title is null && _provider is ICodeLensResolver resolver
					? await resolver.ResolveAsync(lens, runToken).ConfigureAwait(true)
					: lens;

			return resolved.Command is { } command && !_lifetime.IsDisposed && await _tryRunAsync(command, runToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (_lifetime.IsDisposed && !cancellationToken.IsCancellationRequested)
		{
			// The disposal canceled the resolve or the host call, and the owner that is gone has nothing left to run.
			return false;
		}
	}

	/// <summary>
	/// Cancels the request in flight and the scheduled one, and calls <see cref="CodeLensControllerHooks.Detach"/>.
	/// </summary>
	/// <remarks>
	/// No hook other than <see cref="CodeLensControllerHooks.Detach"/> runs after disposal, and the method
	/// is idempotent.
	/// </remarks>
	public void Dispose()
	{
		if (_lifetime.IsDisposed)
			return;

		if (_provider is IFeatureRefreshSource refreshSource)
			refreshSource.FeatureRefreshRequested -= HandleFeatureRefreshRequested;

		CancelResolveCalls();

		_lifetime.Dispose();
		_debouncer.Dispose();
		_viewportDebouncer.Dispose();

		if (_detach is { } detach)
			CallbackContainment.TryRun(detach, ReportHostCallbackFault);
	}

	// The provider raises the event on a thread of its own, so the controller asks on its dispatcher.
	private void HandleFeatureRefreshRequested(object? sender, FeatureRefreshRequestedEventArgs e)
	{
		if (e.Kind != FeatureRefreshKind.CodeLenses)
			return;

		_dispatcher.Post(() =>
		{
			if (!_lifetime.IsDisposed && !_isDocumentReplaced && _isEnabled)
				_ = RequestAsync();
		});
	}

	private async Task RequestAsync()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || !_isEnabled)
			return;

		// The request supersedes the outstanding one before it reads the text, and its generation is taken before the read, so an edit that
		// lands from here on makes this request stale.
		CancelResolveCalls();
		_viewportDebouncer.Cancel();
		_lifetime.CancelAndInvalidate();
		int generation = _lifetime.AdvanceGeneration();

		_resolveCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.LifetimeToken);
		CancellationToken resolveToken = _resolveCancellation.Token;

		if (!CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text) || text is null)
			return;

		bool failureReported = false;

		try
		{
			// The provider's continuation can resume on any thread, so the currency check and the show are one step on the dispatcher.
			await _lifetime
				.RunAsync(
					state: new CodeLensRequest(_documentUri, text),
					computeAsync: _provider.GetCodeLensesAsync,

					apply: lenses =>
						_dispatcher.Invoke(() =>
						{
							// A provider that has no answer returns null, so the lenses on show stay.
							if (lenses is null || !_lifetime.IsCurrent(generation))
								return;

							List<CodeLens> listed = [.. lenses.Where(lens => lens.Range.FitsWithin(text.Length))];

							_list = new LensList(generation, listed, resolveToken);

							// The shown lines are read before the show, because the show redraws the text view and invalidates its visual lines until the next layout.
							ResolveVisibleLenses();

							Show([.. listed]);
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
			// An edit, a newer request or disposal canceled the request; whatever canceled it owns the shown lenses.
		}
		catch (Exception exception)
		{
			if (_lifetime.IsDisposed || failureReported)
				return;

			LogRequestFailed(_logger, exception);
		}
	}

	// Asks the provider for the lenses without text that the editor shows now and no earlier call asked about, a few at a time.
	private void ResolveVisibleLenses()
	{
		if (_list is not { } list || _provider is not ICodeLensResolver resolver)
			return;

		if (_lifetime.IsDisposed || _isDocumentReplaced || !_lifetime.IsCurrent(list.Generation))
			return;

		if (!CallbackContainment.TryRun(_getVisibleRange, ReportHostCallbackFault, out TextRange? visible) || visible is not { } shown)
			return;

		int workersToStart;

		lock (list.Pending)
		{
			for (int index = 0; index < list.Lenses.Count; index++)
			{
				CodeLens lens = list.Lenses[index];

				if (lens.Title is null && !list.IsRequested[index] && shown.Touches(lens.Range.Offset))
				{
					list.IsRequested[index] = true;
					list.Pending.Enqueue(index);
				}
			}

			workersToStart = Math.Min(_maxConcurrentResolves - list.Workers, list.Pending.Count - list.Workers);
			list.Workers += Math.Max(workersToStart, 0);
		}

		for (int worker = 0; worker < workersToStart; worker++)
			_ = Task.Run(() => WorkAsync(resolver, list));
	}

	// A worker takes the queued lenses in turn until the queue is empty or the list is stale, and each result is applied on the dispatcher.
	private async Task WorkAsync(ICodeLensResolver resolver, LensList list)
	{
		while (true)
		{
			int index;

			lock (list.Pending)
			{
				if (list.Pending.Count == 0 || !_lifetime.IsCurrent(list.Generation))
				{
					list.Workers--;
					return;
				}

				index = list.Pending.Dequeue();
			}

			CodeLens lens = list.Lenses[index];
			CodeLens resolved;

			try
			{
				resolved = await resolver.ResolveAsync(lens, list.CancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				continue;
			}
			catch (Exception exception)
			{
				LogResolveFailed(_logger, exception);
				continue;
			}

			if (ReferenceEquals(resolved, lens))
				continue;

			try
			{
				_dispatcher.Post(() => ApplyResolved(list, index, resolved));
			}
			catch (Exception exception)
			{
				// A dispatcher that has shut down rejects the call, and nothing is left to show the lenses on; any other failure ends the worker too.
				if (exception is not (OperationCanceledException or InvalidOperationException))
					LogResolveFailed(_logger, exception);

				lock (list.Pending)
					list.Workers--;

				return;
			}
		}
	}

	// The resolved lenses of one dispatcher turn are shown together: the first result queues the show behind the results that arrived with it.
	private void ApplyResolved(LensList list, int index, CodeLens resolved)
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || !_lifetime.IsCurrent(list.Generation))
			return;

		list.Lenses[index] = resolved;

		if (list.IsShowQueued)
			return;

		list.IsShowQueued = true;

		_dispatcher.Post(
			() =>
			{
				list.IsShowQueued = false;

				if (!_lifetime.IsDisposed && !_isDocumentReplaced && _lifetime.IsCurrent(list.Generation))
					Show([.. list.Lenses]);
			},

			UiDispatcherPriority.Background
		);
	}

	// The source is canceled before it is disposed, so a resolve call that registers on its token afterwards sees it canceled.
	private void CancelResolveCalls()
	{
		if (_resolveCancellation is not { } cancellation)
			return;

		_resolveCancellation = null;

		cancellation.Cancel();
		cancellation.Dispose();
	}

	private void Show(IReadOnlyList<CodeLens> lenses) => CallbackContainment.TryRun(() => _showLenses(lenses), ReportHostCallbackFault);

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);

	// The lenses that one answer listed, with the bookkeeping of their resolve calls. The lenses are read on the pool threads of the workers and
	// replaced on the dispatcher thread, one slot each; the queue, the flags and the worker count are guarded by the lock on the queue.
	private sealed class LensList(int generation, List<CodeLens> lenses, CancellationToken cancellationToken)
	{
		internal int Generation { get; } = generation;

		internal List<CodeLens> Lenses { get; } = lenses;

		internal CancellationToken CancellationToken { get; } = cancellationToken;

		internal Queue<int> Pending { get; } = new();

		// Whether a resolve call was sent for the lens, so a lens that stays without text is not asked about again.
		internal bool[] IsRequested { get; } = new bool[lenses.Count];

		internal int Workers { get; set; }

		// Whether a show of the list waits behind the results of the current dispatcher turn; read and written on the dispatcher thread.
		internal bool IsShowQueued { get; set; }
	}
}
