using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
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
/// <para>
/// A lens that the provider lists without text is resolved when the provider implements <see cref="ICodeLensResolver"/>, a few at a time, and
/// the controller shows the list again as each lens gains its text. A provider that also implements <see cref="IFeatureRefreshSource"/> makes
/// the controller ask again at once when the provider says its lenses are stale. <see cref="RunAsync"/> runs the command of a lens the user chose.
/// </para>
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
	private readonly Action<IReadOnlyList<CodeLens>> _showLenses;
	private readonly Func<CodeActionCommand, CancellationToken, Task<bool>> _tryRunAsync;
	private readonly Action? _detach;
	private readonly ILogger _logger;
	private readonly int _resolveParallelism;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();

	// The token of the resolve calls of the latest request, which an edit or a newer request cancels so a resolve call that nothing will show stops.
	private CancellationTokenSource? _resolveCancellation;

	// Set once the editor replaced its document: a request must never carry another document's text under the fixed id.
	private bool _isDocumentReplaced;

	/// <param name="documentUri">
	/// The document
	/// whose lenses the controller shows: the URI that each request carries. The controller serves that one document,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">document rule</see>
	/// says.
	/// </param>
	/// <param name="provider">
	/// The provider the controller asks, which also resolves a lens when it implements <see cref="ICodeLensResolver"/>
	/// and asks again when it implements <see cref="IFeatureRefreshSource"/>.
	/// </param>
	/// <param name="hooks">The editor callbacks; the hook group documents which members are required.</param>
	/// <param name="dispatcher">The dispatcher whose thread the members, the settle timer and the hooks run on.</param>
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
		ArgumentNullException.ThrowIfNull(hooks.ShowLenses);
		ArgumentNullException.ThrowIfNull(hooks.TryRunAsync);

		// The controller shows its lenses on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		CodeLensControllerOptions resolvedOptions = options ?? CodeLensControllerOptions.Default;

		_documentUri = documentUri;
		_provider = provider;
		_dispatcher = dispatcher;
		_getText = hooks.GetText;
		_showLenses = hooks.ShowLenses;
		_tryRunAsync = hooks.TryRunAsync;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;
		_resolveParallelism = resolvedOptions.ResolveParallelism;
		_debouncer = new DispatcherDebouncer(resolvedOptions.SettleDelay, dispatcher);

		if (provider is IFeatureRefreshSource refreshSource)
			refreshSource.FeatureRefreshRequested += HandleFeatureRefreshRequested;

		dispatcher.Post(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports an edit of the document, which drops the answer in flight and restarts the settle delay.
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
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		_debouncer.Arm(() => _ = RequestAsync());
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

		Show([]);
	}

	/// <summary>
	/// Runs the command of a lens the user chose through <see cref="CodeLensControllerHooks.TryRunAsync"/>.
	/// </summary>
	/// <param name="lens">A lens the provider listed.</param>
	/// <param name="cancellationToken">A token that can cancel the resolution and the run.</param>
	/// <returns>
	/// <see langword="true"/> when the host ran the command; <see langword="false"/> when the lens has no command,
	/// the host did not run it, or the controller is disposed.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="lens"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// A lens without text is resolved first, when the provider implements <see cref="ICodeLensResolver"/>.
	/// The run works after <see cref="HandleDocumentReplaced"/>, because the command does not depend on the text.
	/// A failure of the provider or the host reaches the caller.
	/// </remarks>
	public async Task<bool> RunAsync(CodeLens lens, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lens);

		if (_lifetime.IsDisposed)
			return false;

		_dispatcher.VerifyAccess();

		CodeLens resolved =
			lens.Title is null && _provider is ICodeLensResolver resolver
				? await resolver.ResolveAsync(lens, cancellationToken).ConfigureAwait(true)
				: lens;

		return resolved.Command is { } command && !_lifetime.IsDisposed && await _tryRunAsync(command, cancellationToken).ConfigureAwait(true);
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

		if (_detach is { } detach)
			CallbackContainment.TryRun(detach, ReportHostCallbackFault);
	}

	// The provider raises the event on a thread of its own, so the controller asks on its dispatcher.
	private void HandleFeatureRefreshRequested(object? sender, FeatureRefreshRequestedEventArgs e)
	{
		if (e.Kind != FeatureRefreshKinds.CodeLenses)
			return;

		_dispatcher.Post(() =>
		{
			if (!_lifetime.IsDisposed && !_isDocumentReplaced)
				_ = RequestAsync();
		});
	}

	private async Task RequestAsync()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		// The request supersedes the outstanding one before it reads the text, and its generation is taken before the read, so an edit that
		// lands from here on makes this request stale.
		CancelResolveCalls();
		_lifetime.CancelAndInvalidate();
		int generation = _lifetime.AdvanceGeneration();

		_resolveCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.LifetimeToken);
		CancellationToken resolveToken = _resolveCancellation.Token;

		if (!CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text) || text is null)
			return;

		bool failureReported = false;
		List<CodeLens>? listed = null;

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

							listed = [.. lenses.Where(lens => lens.Range.FitsWithin(text.Length))];
							Show([.. listed]);
						}),

					onFailure: exception =>
					{
						failureReported = true;
						LogRequestFailed(_logger, exception);
					}
				)
				.ConfigureAwait(true);

			if (listed is { } toResolve && _provider is ICodeLensResolver resolver)
				await ResolveAsync(resolver, generation, lenses: toResolve, cancellationToken: resolveToken).ConfigureAwait(true);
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

	// A few workers take the unresolved lenses in turn, and each resolved lens replaces its slot and shows the list again.
	private async Task ResolveAsync(ICodeLensResolver resolver, int generation, List<CodeLens> lenses, CancellationToken cancellationToken)
	{
		var pending = new Queue<int>(Enumerable.Range(0, lenses.Count).Where(index => lenses[index].Title is null));

		if (pending.Count == 0)
			return;

		async Task WorkAsync()
		{
			while (_lifetime.IsCurrent(generation))
			{
				int index;

				lock (pending)
				{
					if (pending.Count == 0)
						return;

					index = pending.Dequeue();
				}

				CodeLens resolved;

				try
				{
					resolved = await resolver.ResolveAsync(lenses[index], cancellationToken).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					return;
				}
				catch (Exception exception)
				{
					LogResolveFailed(_logger, exception);
					continue;
				}

				if (ReferenceEquals(resolved, lenses[index]))
					continue;

				_dispatcher.Invoke(() =>
				{
					if (!_lifetime.IsCurrent(generation))
						return;

					lenses[index] = resolved;
					Show([.. lenses]);
				});
			}
		}

		await Task.WhenAll(Enumerable.Range(0, Math.Min(_resolveParallelism, pending.Count)).Select(_ => Task.Run(WorkAsync))).ConfigureAwait(true);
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
}
