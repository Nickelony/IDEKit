using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text.Validation;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;

/// <summary>Coordinates hover requests, request invalidation, and hover-versus-diagnostic popup display.</summary>
/// <remarks>
/// <para>
/// The controller asks its <see cref="IHoverPointerSource"/> for the document offset under the pointer, and it shows a
/// result only under the rules of the list below. A request at an offset of the host,
/// <see cref="RequestAsync(int, CancellationToken)"/>, reads no pointer: it checks the result against that offset instead.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A completed result of a pointer request is shown only when its request is still current, the source still reports the
/// same request offset, and the optional host context version is unchanged; a request at an offset of the host needs no
/// source answer.
/// </description>
/// </item>
/// <item>
/// <description>
/// A pointer request while the source reports no offset, for example after the pointer left the editor with no move
/// since, has no hover target. The evaluation then requests nothing and asks the host to hide its popup.
/// </description>
/// </item>
/// <item>
/// <description>
/// A failure inside a hover evaluation is contained and logged rather than propagated to the caller. The containment
/// wraps the whole evaluation, so it also covers exceptions thrown by the host popup callback.
/// </description>
/// </item>
/// <item>
/// <description>
/// When a valid hovered offset was resolved before the failure, the display decision falls back to a diagnostic popup
/// when one is available, and to a hide request when none is.
/// </description>
/// </item>
/// <item>
/// <description>
/// A failure before a valid hovered offset exists, such as one while resolving the offset under the pointer, is only
/// logged, because there is no display target.
/// </description>
/// </item>
/// <item>
/// <description>A provider failure shows its fallback under the same conditions as a completed result.</description>
/// </item>
/// <item>
/// <description>
/// A superseded request that faults after a newer evaluation already published its decision leaves that newer state
/// untouched, and so does a failure that arrives after the pointer left or the host context changed.
/// </description>
/// </item>
/// <item>
/// <description>
/// The controller does not debounce hover requests. Hover-intent policy, such as an initial delay, belongs to whoever
/// calls <see cref="RequestAsync(CancellationToken)"/>, which in the editor bindings is the pointer source once the pointer rests.
/// </description>
/// </item>
/// <item>
/// <description>
/// The publication steps compare a generation that every new request, supersession, cancellation, and invalidation
/// advances. They also check that the controller is not disposed, so a stale result or fallback is never displayed,
/// whichever thread the provider continuation ran on.
/// </description>
/// </item>
/// </list>
/// <para>
/// The controller exposes no readable presentation state: the host owns the hover popup and receives every display
/// decision through the single <see cref="HoverControllerHooks.ShowHover"/> callback.
/// </para>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class HoverController : IDisposable
{
	[LoggerMessage(EventId = 1010, EventName = "HoverRequestFailed", Level = LogLevel.Warning, Message = "Hover request failed.")]
	private static partial void LogHoverRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(EventId = 1011, EventName = "HoverHostCallbackFailed", Level = LogLevel.Warning, Message = "A hover host callback failed.")]
	private static partial void LogHoverHostCallbackFailed(ILogger logger, Exception? exception);

	private readonly ILogger _logger;
	private readonly IHoverPointerSource _pointerSource;
	private readonly IHoverProvider? _provider;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<int, HoverDecision> _buildDecision;
	private readonly Func<int, HoverRequest?>? _buildRequest;
	private readonly Func<int, int?>? _resolveRequestOffset;
	private readonly Action<HoverInformation?, Diagnostic?, int?> _showHover;
	private readonly Func<int>? _getContextVersion;

	private readonly RequestLifetime _lifetime = new();

	/// <param name="pointerSource">
	/// The source of the document offset under the pointer, which the controller owns once this constructor returns
	/// and disposes in <see cref="Dispose"/>; when the constructor throws, the caller still owns it.
	/// </param>
	/// <param name="provider">
	/// The provider that supplies the hover content for a request, or <see langword="null"/> for a controller
	/// that shows the diagnostic under the pointer and asks for no hover content.
	/// </param>
	/// <param name="hooks">The hover callbacks; the hook group documents which members are required.</param>
	/// <param name="dispatcher">
	/// The dispatcher whose thread the interactive members, the pointer reads and the display callback run on.
	/// </param>
	/// <param name="logger">An optional logger for request failures.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="pointerSource"/>, <paramref name="hooks"/>,
	/// or <paramref name="dispatcher"/> is <see langword="null"/>, or a required hook is <see langword="null"/>;
	/// <see cref="HoverControllerHooks.BuildRequest"/> is required when <paramref name="provider"/> is supplied.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread of <paramref name="dispatcher"/>.
	/// </exception>
	public HoverController(
		IHoverPointerSource pointerSource,
		IHoverProvider? provider,
		HoverControllerHooks hooks,
		IUiDispatcher dispatcher,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(pointerSource);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks.ShowHover);

		if (provider is not null)
			ArgumentNullException.ThrowIfNull(hooks.BuildRequest);

		// The controller reads the pointer and shows popups on the dispatcher's thread, so creation on another thread fails fast and
		// RequestAsync verifies the thread before it reads the source.
		dispatcher.VerifyAccess();

		_logger = logger ?? NullLogger.Instance;
		_pointerSource = pointerSource;
		_provider = provider;
		_dispatcher = dispatcher;
		_buildDecision = hooks.BuildDecision ?? RequestAndShowContentAt;
		_buildRequest = hooks.BuildRequest;
		_resolveRequestOffset = hooks.ResolveRequestOffset;
		_showHover = hooks.ShowHover;
		_getContextVersion = hooks.GetContextVersion;
	}

	/// <summary>
	/// Requests hover content for the document offset under the pointer, then shows it or a diagnostic,
	/// or hides the popup when there is nothing to show.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// A task that completes after the evaluation concluded; a contained failure is logged instead of faulting it.
	/// </returns>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the controller's dispatcher thread; the returned task faults.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the call or while the request ran; the returned task is canceled
	/// and the evaluation makes no display decision for the canceled request.
	/// </exception>
	/// <remarks>
	/// Only the cancellation of <paramref name="cancellationToken"/> propagates. A request that a newer evaluation superseded,
	/// <see cref="CancelInFlightRequest"/> and the disposal of the controller end the task normally.
	/// </remarks>
	[SuppressMessage(
		"ApiDesign",
		"RS0027:API with optional parameter(s) should have the most parameters among its public overloads",
		Justification = "The overload with an offset takes a required token, so a call without arguments binds only here."
	)]
	public Task RequestAsync(CancellationToken cancellationToken = default) => RequestCoreAsync(pinnedOffset: null, cancellationToken);

	/// <summary>
	/// Requests hover content for a document offset that the host names, then shows it or a diagnostic, or hides the
	/// popup when there is nothing to show, as a keyboard command that hovers at the caret does.
	/// </summary>
	/// <param name="offset">
	/// The zero-based document offset to hover; the pointer plays no part. An offset past the end of the document is not
	/// refused here: it fails inside the decision or the request builder of the host, and the failure is logged as a hover
	/// failure.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// A task that completes after the evaluation concluded; a contained failure is logged instead of faulting it.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative; the returned task faults.</exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the controller's dispatcher thread; the returned task faults.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the call or while the request ran; the returned task is canceled
	/// and the evaluation makes no display decision for the canceled request.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The evaluation is that of <see cref="RequestAsync(CancellationToken)"/> with <paramref name="offset"/> in place of the
	/// pointer's offset: the same decision, request, supersession and fallback rules apply, and a completed result is shown
	/// while the request is current and the host context version is unchanged. The pointer is not read, so a pointer that
	/// leaves the editor or rests elsewhere does not reject the result.
	/// </para>
	/// <para>
	/// The token is required so that only <see cref="RequestAsync(CancellationToken)"/> carries an optional parameter.
	/// </para>
	/// </remarks>
	public Task RequestAsync(int offset, CancellationToken cancellationToken) => RequestCoreAsync(offset, cancellationToken);

	private async Task RequestCoreAsync(int? pinnedOffset, CancellationToken cancellationToken)
	{
		if (_lifetime.IsDisposed)
			return;

		_dispatcher.VerifyAccess();

		if (pinnedOffset is { } offset)
			ArgumentOutOfRangeException.ThrowIfNegative(offset);

		// A token that is canceled before the call leaves the request in flight and the popup as they are.
		cancellationToken.ThrowIfCancellationRequested();

		int? hoveredOffset = null;
		HoverDecision decision = default;

		bool requestStarted = false;
		bool failureReported = false;

		try
		{
			hoveredOffset = pinnedOffset ?? _pointerSource.GetHoveredOffset();

			if (hoveredOffset is null)
			{
				// The latest evaluation found no hover target, so pending work is superseded before the
				// "pointer left" result is applied, and the host hides its popup.
				Supersede();
				_showHover(null, null, null);

				return;
			}

			decision = _buildDecision(hoveredOffset.Value);

			if (!decision.ShouldRequestHover || _provider is not { } provider || _buildRequest is not { } buildRequest)
			{
				// The latest evaluation decided that no request should be made, or the controller has no provider to ask, so an older
				// in-flight request must not publish its result after the fact.
				Supersede();
				ShowDiagnosticFallback(decision, hoveredOffset.Value);

				return;
			}

			// The host vetoes a request it cannot serve, for example a document it does not track, which concludes the evaluation like a
			// state that declined the request.
			HoverRequest? request = buildRequest(decision.RequestOffset);

			if (request is null)
			{
				Supersede();
				ShowDiagnosticFallback(decision, decision.RequestOffset);

				return;
			}

			int contextVersion = _getContextVersion?.Invoke() ?? 0;

			// The request starts a new generation, so a result of an earlier request cannot publish after this point.
			int generation = _lifetime.AdvanceGeneration();

			(HoverDecision Decision, int ContextVersion, int Generation, int? PinnedOffset) requestState = (
				Decision: decision,
				ContextVersion: contextVersion,
				Generation: generation,
				PinnedOffset: pinnedOffset
			);

			requestStarted = true;

			// The gate cancels the previous request and discards its results when a newer one starts. The pointer, context and generation checks run in the marshaled publication,
			// after the provider's await, which can resume on a thread-pool thread, so the pointer resolution and the host display callback marshal to the owner's thread.
			
			// The failure callback runs only while this request owns the slot, so a superseded failure neither reaches the host nor replaces the newer display decision.
			RequestOutcome outcome = await _lifetime
				.RunAsync(
					state: requestState,
					computeAsync: (_, requestToken) => provider.GetHoverAsync(request, requestToken),
					apply: hoverInfo => _dispatcher.Invoke(() => ShowCompletedHover(requestState, hoveredOffset.Value, hoverInfo)),

					onFailure: exception =>
					{
						failureReported = true;
						LogHoverRequestFailed(_logger, exception);
						ApplyRequestFailure(requestState, hoveredOffset.Value);
					},

					cancellationToken: cancellationToken
				)
				.ConfigureAwait(true);

			// The lifetime reports a canceled caller token as Canceled, like CancelInFlightRequest, which only the token tells apart. The token of
			// the caller propagates (C21), and the rest of the cancellations stay contained (C7).
			if (outcome == RequestOutcome.Canceled && !_lifetime.IsDisposed)
				cancellationToken.ThrowIfCancellationRequested();
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// A superseded hover request reports cancellation, not a failure; the superseding evaluation applies
			// its own display decision.
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			if (_lifetime.IsDisposed || failureReported)
				return;

			LogHoverRequestFailed(_logger, exception);

			// The failure callback logs and applies the fallback of an admitted request, so this path logs only the failure of a superseded one.

			// A failure before any request was admitted, such as a throwing state or request builder, has no request to own the display decision.
			// The failing evaluation is the newest, so it supersedes the outstanding request, and the fallback shows only when a hovered offset was resolved.
			if (!requestStarted && hoveredOffset is { } failedOffset)
			{
				Supersede();

				// A failure after the decision asked for a request, such as a throwing request builder, targets the request offset, and an
				// earlier one targets the hovered offset.
				int targetOffset = decision.ShouldRequestHover ? decision.RequestOffset : failedOffset;
				CallbackContainment.TryRun(() => ShowDiagnosticFallback(decision, targetOffset), ReportHostCallbackFault);
			}
		}
	}

	/// <summary>
	/// How long the pointer rests over the text before the controller requests a hover, or <see langword="null"/> to
	/// request one only when the host calls <see cref="RequestAsync(CancellationToken)"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// <para>
	/// It starts at <see cref="HoverPointerOptions.RestDelay"/> and a host changes it while the controller lives, so a
	/// host that tunes the delay does not rebuild the controller. The next move of the pointer waits for the new
	/// delay; a request that is already waiting is canceled when the value becomes <see langword="null"/>, and otherwise
	/// runs at its old time.
	/// </para>
	/// <para>
	/// A pointer source that does not request hovers on its own, such as a source of a host, reads
	/// <see langword="null"/> and ignores an assignment.
	/// </para>
	/// </remarks>
	public TimeSpan? RestDelay
	{
		get => _pointerSource.RestDelay;
		set
		{
			if (_lifetime.IsDisposed)
				return;

			_dispatcher.VerifyAccess();

			if (value is { } delay)
				NumericValidation.ValidateNonNegative(delay, nameof(RestDelay));

			_pointerSource.RestDelay = value;
		}
	}

	/// <summary>Cancels the in-flight hover request, if any.</summary>
	/// <remarks>
	/// The canceled request's result is rejected because its cancellation token is canceled;
	/// use <see cref="InvalidateRequests"/> to reject outstanding requests without canceling them.
	/// </remarks>
	public void CancelInFlightRequest()
	{
		_lifetime.CancelInFlightRequest();
		_lifetime.AdvanceGeneration();
	}

	// Supersedes the request in flight: it is canceled and its result is rejected as stale.
	// The latest hover evaluation applies this when it decides that no request will be made.
	private void Supersede()
	{
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();
	}

	/// <summary>Marks outstanding hover requests as stale so completed results are ignored.</summary>
	public void InvalidateRequests()
	{
		_lifetime.InvalidateRequests();
		_lifetime.AdvanceGeneration();
	}

	/// <summary>
	/// Cancels the in-flight hover request, marks outstanding work as stale, and disposes the pointer source.
	/// </summary>
	/// <remarks>
	/// Disposal does not dismiss host popups: the host must close any visible hover or diagnostic popup
	/// as part of its own teardown, and the controller does not call <c>ShowHover</c> after disposal. After disposal,
	/// <see cref="RequestAsync(CancellationToken)"/> and <see cref="RequestAsync(int, CancellationToken)"/> return
	/// a completed task, and <see cref="CancelInFlightRequest"/> and <see cref="InvalidateRequests"/> do nothing.
	/// </remarks>
	public void Dispose()
	{
		if (_lifetime.IsDisposed)
			return;

		_lifetime.Dispose();
		_pointerSource.Dispose();
	}

	private bool IsContextVersionCurrent(int contextVersion) => _getContextVersion is null || contextVersion == _getContextVersion();

	// Publishes a completed hover result on the owner's thread. The checks run here, so the acceptance decision and the display form one dispatched step, and an accepted result is shown for the pointer's current offset.
	// A throwing check still propagates, so the caller's fallback applies, and only the host show callback is contained and logged as a host-callback failure.
	private void ShowCompletedHover(
		(HoverDecision Decision, int ContextVersion, int Generation, int? PinnedOffset) state,
		int hoveredOffset,
		HoverInformation? hoverInfo
	)
	{
		if (TryResolveDisplayState(state, hoveredOffset, out HoverDecision displayState))
			CallbackContainment.TryRun(() => ShowBestHover(hoverInfo, displayState, state.Decision.RequestOffset), ReportHostCallbackFault);
	}

	/// <summary>
	/// Checks whether the outcome of a hover request, a completed result or the fallback of a failure, may be displayed
	/// and resolves the evaluation state that the publication callback displays.
	/// </summary>
	/// <param name="state">
	/// The evaluation state captured when the hover request started, with the host context version and the generation.
	/// </param>
	/// <param name="hoveredOffset">The offset that was hovered when the request started.</param>
	/// <param name="displayState">
	/// The evaluation state to display for an accepted outcome; <see langword="default"/> when the outcome is rejected.
	/// </param>
	/// <returns><see langword="true"/> when the outcome may be displayed; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The outcome is rejected when the controller is disposed or a newer request, a supersession, a cancellation,
	/// or an invalidation made the request stale. It is also rejected when the host context version changed
	/// since the request started, when the pointer resolves to no offset, or when the pointer now maps to a different
	/// request offset than the one the request carries. The pointer maps to the request offset of the decision that
	/// <c>BuildDecision</c> builds for the hovered offset, or to the offset that the <c>ResolveRequestOffset</c> hook
	/// answers when the host supplies it.
	/// </remarks>
	private bool TryResolveDisplayState(
		(HoverDecision Decision, int ContextVersion, int Generation, int? PinnedOffset) state,
		int hoveredOffset,
		out HoverDecision displayState
	)
	{
		displayState = default;

		if (!_lifetime.IsCurrent(state.Generation) || !IsContextVersionCurrent(state.ContextVersion))
			return false;

		// The pointer is re-checked against the same offset before a completed result is shown; a pointer that left the
		// editor, or maps to no offset, rejects the result. A request for an offset of the host has no pointer to check, so
		// that offset is the current one.
		if ((state.PinnedOffset ?? _pointerSource.GetHoveredOffset()) is not { } currentHoveredOffset)
			return false;

		// A host that supplies the hook owns the hover targeting decision, and a null answer means the host vetoed the position. The hook is asked
		// first, so the decision is built only for a match, which is the saving of the hook.
		if (_resolveRequestOffset is not null && _resolveRequestOffset(currentHoveredOffset) != state.Decision.RequestOffset)
			return false;

		// The earlier evaluation state is reused when the pointer still targets the same offset.
		HoverDecision currentDecision = currentHoveredOffset == hoveredOffset ? state.Decision : _buildDecision(currentHoveredOffset);

		// Without the hook, the decision that the host builds for the hovered offset names the request offset, so a decision that remaps the
		// offset matches itself.
		if (_resolveRequestOffset is null && (currentDecision.ShouldRequestHover ? currentDecision.RequestOffset : null) != state.Decision.RequestOffset)
			return false;

		displayState = currentDecision;

		return true;
	}

	// The failure recovery runs a host popup callback from the failure callback. A throwing callback, or a dispatcher that is shutting down while it is marshaled, would escape the caller's event handler, so failures are logged instead.
	private void ApplyRequestFailure((HoverDecision Decision, int ContextVersion, int Generation, int? PinnedOffset) state, int hoveredOffset)
	{
		CallbackContainment.TryRun(
			() =>
				_dispatcher.Invoke(() =>
				{
					// The fallback is dispatched and accepted under the conditions of a completed result, so it shows nothing when a newer evaluation,
					// a disposal, a pointer that left, or a host context change made the request stale.
					if (TryResolveDisplayState(state, hoveredOffset, out HoverDecision displayState))
						ShowDiagnosticFallback(displayState, state.Decision.RequestOffset);
				}),

			ReportHostCallbackFault
		);
	}

	private void ReportHostCallbackFault(Exception exception) => LogHoverHostCallbackFailed(_logger, exception);

	// Reports the diagnostic fallback when the evaluation state allows it, and a hide request otherwise, so
	// every evaluation ends in exactly one display decision; the state supplies the permissions, and this
	// controller applies the fallback rule.
	// The decision of a host that supplies no BuildDecision: request hover at the hovered offset and show the content.
	private static HoverDecision RequestAndShowContentAt(int hoveredOffset)
	{
		return new()
		{
			ShouldRequestHover = true,
			RequestOffset = hoveredOffset,
			CanShowHoverContent = true,
		};
	}

	private void ShowDiagnosticFallback(HoverDecision decision, int? targetOffset) =>
		_showHover(null, decision.CanShowDiagnosticFallback ? decision.Diagnostic : null, targetOffset);

	private void ShowBestHover(HoverInformation? hoverInfo, HoverDecision decision, int? targetOffset)
	{
		if (!decision.CanShowHoverContent)
		{
			// The display state forbids the popup, so the evaluation resolves to hiding it.
			_showHover(null, null, targetOffset);
			return;
		}

		// Hover content and diagnostic messages are non-blank by construction, so the state passes
		// them through directly; a null hover result passes through as no hover content.
		_showHover(hoverInfo, decision.Diagnostic, targetOffset);
	}
}
