using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.Editor.LineStatus;
using Nickelony.CodeKit.Editor.Notifications;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

/// <summary>
/// Coordinates code-action requests for an editor: it watches the editor context, debounces the requests
/// that context changes cause, and publishes the actions and the line their indicator belongs to.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The host's request builder maps each settled <see cref="CodeActionEditorContext"/> to the range to ask about, and a
/// <see langword="null"/> request vetoes the context.
/// </description>
/// </item>
/// <item>
/// <description>
/// The context reads the document text lazily, so a builder that never reads it never copies the document. A host that reads
/// it pays one copy per settled request, which <see cref="CodeActionControllerOptions.DebounceDelay"/> can reduce.
/// </description>
/// </item>
/// <item>
/// <description>
/// A completed result is published only when no newer request, context change, document replacement, cancellation, or
/// invalidation happened since it was asked for, and the controller is not disposed.
/// The indicator belongs to the line the caret was on when the result was published.
/// </description>
/// </item>
/// <item>
/// <description>
/// Caret, selection, and document changes schedule a debounced request by themselves. The host calls
/// <see cref="RequestAsync"/> for state outside the editor, for example after the provider reported new diagnostics, because a diagnostic quick fix can
/// appear without a caret move.
/// </description>
/// </item>
/// </list>
/// <para>
/// A presenter refreshes on <see cref="Changed"/>, reads <see cref="Actions"/>, <see cref="HasActions"/> and <see cref="GetMarkedLineNumbers"/>,
/// and runs an action through <see cref="RunAsync"/>.
/// </para>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class CodeActionController : IDisposable, IChangeNotificationSource, ILineStatusSource
{
	[LoggerMessage(EventId = 1030, EventName = "CodeActionRequestFailed", Level = LogLevel.Warning, Message = "The code-action request failed.")]
	private static partial void LogRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1031,
		EventName = "CodeActionHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "A code-action host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1032,
		EventName = "CodeActionStale",
		Level = LogLevel.Information,
		Message = "The code action '{Title}' was not applied because the text it was offered for has changed."
	)]
	private static partial void LogStale(ILogger logger, string title);

	[LoggerMessage(
		EventId = 1033,
		EventName = "CodeActionNotResolved",
		Level = LogLevel.Warning,
		Message = "The code action '{Title}' was not applied because the provider could not resolve it into an edit or a command."
	)]
	private static partial void LogNotResolved(ILogger logger, string title);

	[LoggerMessage(
		EventId = 1034,
		EventName = "CodeActionCommandNotRun",
		Level = LogLevel.Warning,
		Message = "The provider did not run the command '{Command}' of the code action '{Title}'."
	)]
	private static partial void LogCommandNotRun(ILogger logger, string command, string title);

	[LoggerMessage(
		EventId = 1035,
		EventName = "CodeActionEditRefused",
		Level = LogLevel.Warning,
		Message = "The host refused the edit of the code action '{Title}', so its command did not run."
	)]
	private static partial void LogEditRefused(ILogger logger, string title);

	private readonly ICodeActionEditorContextSource _contextSource;
	private readonly IUiDispatcher _dispatcher;
	private readonly ICodeActionProvider _provider;
	private readonly Func<CodeActionEditorContext, CodeActionRequest?> _buildRequest;
	private readonly Func<WorkspaceEdit, CancellationToken, Task<bool>> _applyEditAsync;
	private readonly ILogger _logger;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();
	private readonly List<int> _markedLineNumbers = [];
	private readonly IReadOnlyList<int> _markedLineNumbersView;

	// The actions whose execution is still running, so a second call for one of them does nothing.
	private readonly HashSet<CodeAction> _running = [];

	private int _indicatorLineNumber;

	// The context the published actions were requested for, whose snapshot text the actions address.
	private CodeActionEditorContext? _publishedContext;

	/// <param name="contextSource">
	/// The source of the editor context, which the controller owns once this constructor returns
	/// and disposes in <see cref="Dispose"/>; when the constructor throws, the caller still owns it.
	/// </param>
	/// <param name="provider">The provider that supplies the code actions for a request.</param>
	/// <param name="hooks">The host callbacks.</param>
	/// <param name="dispatcher">
	/// The dispatcher the debounce timer, the reads of the source, and the publication steps run on.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request failures.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="contextSource"/>, <paramref name="provider"/>,
	/// or <paramref name="dispatcher"/> is <see langword="null"/>, or a required hook is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread of <paramref name="dispatcher"/>.
	/// </exception>
	public CodeActionController(
		ICodeActionEditorContextSource contextSource,
		ICodeActionProvider provider,
		CodeActionControllerHooks hooks,
		IUiDispatcher dispatcher,
		CodeActionControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(contextSource);
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks.BuildRequest);
		ArgumentNullException.ThrowIfNull(hooks.ApplyEditAsync);

		// The controller reads the source and publishes its state on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		CodeActionControllerOptions resolvedOptions = options ?? CodeActionControllerOptions.Default;

		_contextSource = contextSource;
		_dispatcher = dispatcher;
		_provider = provider;
		_buildRequest = hooks.BuildRequest;
		_applyEditAsync = hooks.ApplyEditAsync;
		_logger = logger ?? NullLogger.Instance;

		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, _dispatcher);
		_markedLineNumbersView = _markedLineNumbers.AsReadOnly();

		contextSource.Changed += HandleContextChanged;
		contextSource.DocumentReplaced += HandleDocumentReplaced;
	}

	/// <summary>
	/// The actions published for the current context, in provider order, or an empty list when none are available.
	/// </summary>
	/// <remarks>
	/// The returned list is the controller's read-only snapshot. It is replaced wholesale whenever a request
	/// publishes a new result, so a caller reads it after <see cref="Changed"/> (or immediately before opening a menu)
	/// instead of caching it across context changes.
	/// </remarks>
	public IReadOnlyList<CodeAction> Actions { get; private set; } = [];

	/// <summary>
	/// Whether the controller has published actions; it clears this together with <see cref="Actions"/>.
	/// </summary>
	public bool HasActions { get; private set; }

	/// <summary>
	/// Raised on the dispatcher thread when the published actions change; <see cref="Dispose"/>, which may run on any
	/// thread, raises it once more on the disposing thread.
	/// </summary>
	public event EventHandler? Changed;

	/// <summary>
	/// Requests code actions for the current context immediately, superseding any scheduled or outstanding request.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// A task that completes after the request concluded. Failures are contained: they are logged and clear
	/// the published actions instead of faulting the task.
	/// </returns>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the controller's dispatcher thread; the returned task faults.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the call or while the request ran; the returned task is canceled.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The request discards a result that was still in flight when it started, even when the request itself concludes
	/// without admitting a replacement (a vetoed context or a failing request builder), so a superseded request
	/// can never publish after this call.
	/// </para>
	/// <para>
	/// Only the cancellation of <paramref name="cancellationToken"/> propagates. A request that a newer request or a context change
	/// superseded, <see cref="CancelInFlightRequest"/> and the disposal of the controller end the task normally.
	/// </para>
	/// <para>
	/// The request states <see cref="CodeActionTriggerKind.Invoked"/> unless the request builder of the host states
	/// another kind.
	/// </para>
	/// <para>
	/// A request that the controller schedules after the context settles states
	/// <see cref="CodeActionTriggerKind.Automatic"/> in the same way.
	/// </para>
	/// </remarks>
	public async Task RequestAsync(CancellationToken cancellationToken = default)
	{
		if (_lifetime.IsDisposed)
			return;

		_dispatcher.VerifyAccess();

		// A token that is canceled before the call leaves the published state and the request in flight as they are.
		cancellationToken.ThrowIfCancellationRequested();

		_debouncer.Cancel();
		await RequestActionsAsync(CodeActionTriggerKind.Invoked, cancellationToken).ConfigureAwait(true);
	}

	/// <summary>
	/// Runs an action: the provider resolves it when it has no edit, the host's apply-edit
	/// hook applies it, and the provider then runs its command.
	/// </summary>
	/// <param name="action">
	/// The action to run, normally one of <see cref="Actions"/> or a descendant of one, without children:
	/// a submenu has nothing to run and ends with <see cref="CodeActionRunOutcome.NotResolved"/>.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that can cancel the run; the resolver, the apply-edit hook and the command runner receive it linked with the
	/// controller's lifetime, so the disposal of the controller cancels them too.
	/// </param>
	/// <returns>
	/// A task that completes with the outcome after the action ran or was refused. A failure of the hook,
	/// the resolution or the command is contained and logged instead of faulting the task, and the command does not run
	/// after a failed hook or after a hook that refused the edit (<see cref="CodeActionRunOutcome.EditRefused"/>).
	/// A run that <paramref name="cancellationToken"/> or the disposal of the controller stopped
	/// reports <see cref="CodeActionRunOutcome.Canceled"/>, also when the token was canceled before the call.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="action"/> is <see langword="null"/>; the returned task faults.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the controller's dispatcher thread; the returned task faults.
	/// </exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// An action without an edit that carries provider data is resolved
	/// through <see cref="ICodeActionResolver"/> first, once and only for this action, and the hook receives
	/// the edit of the resolved action. An action that has no edit even then skips the hook, and one that has no command
	/// either, or that has only a command under a provider that cannot run commands, ends with
	/// <see cref="CodeActionRunOutcome.NotResolved"/>. An action that has an edit and a command under such a provider
	/// ends with <see cref="CodeActionRunOutcome.CommandFailed"/> after the hook applied the edit.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A provider that implements <see cref="ICodeActionCommandRunner"/> runs the action's command
	/// after the hook applied the edit, so the command sees the edit applied. A hook that refuses the edit ends
	/// the run with <see cref="CodeActionRunOutcome.EditRefused"/> and logs it, and the command does not run.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The controller refuses an action when the editor's text differs from its request's text, or a newer
	/// publication replaced it, before it resolves or applies anything and again after a resolution, because the user
	/// can type while the provider works.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A second call for an action whose first call is still running
	/// returns <see cref="CodeActionRunOutcome.AlreadyRunning"/>.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// The host's edit pipeline stays the last guard for text that changes between the hook's start and its edit.
	/// </para>
	/// </remarks>
	public async Task<CodeActionRunOutcome> RunAsync(CodeAction action, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(action);

		if (_lifetime.IsDisposed)
			return CodeActionRunOutcome.Canceled;

		_dispatcher.VerifyAccess();

		if (cancellationToken.IsCancellationRequested)
			return CodeActionRunOutcome.Canceled;

		if (!_running.Add(action))
			return CodeActionRunOutcome.AlreadyRunning;

		try
		{
			return await RunCoreAsync(action, cancellationToken).ConfigureAwait(true);
		}
		finally
		{
			_running.Remove(action);
		}
	}

	/// <summary>Cancels the scheduled debounced request, if any, so it never runs.</summary>
	public void CancelScheduledRequest()
	{
		if (_lifetime.IsDisposed)
			return;

		_debouncer.Cancel();
	}

	/// <summary>Cancels the in-flight request, if any, so a cooperative host can stop early.</summary>
	/// <remarks>
	/// The canceled request's result is rejected because its cancellation token is canceled, and so is a result
	/// that a newer request replaced.
	/// </remarks>
	public void CancelInFlightRequest()
	{
		_lifetime.CancelInFlightRequest();
		_lifetime.AdvanceGeneration();
	}

	/// <summary>
	/// Marks outstanding requests as stale so their completed results are discarded without canceling the work.
	/// </summary>
	public void InvalidateRequests()
	{
		_lifetime.InvalidateRequests();
		_lifetime.AdvanceGeneration();
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_lifetime.IsDisposed)
			return;

		_lifetime.Dispose();

		_contextSource.Changed -= HandleContextChanged;
		_contextSource.DocumentReplaced -= HandleDocumentReplaced;

		_debouncer.Dispose();

		Actions = [];
		HasActions = false;

		_publishedContext = null;

		_markedLineNumbers.Clear();

		try
		{
			// A presenter that is still attached refreshes without the indicator; a detached one has already unsubscribed from the event.
			Changed?.Invoke(this, EventArgs.Empty);
		}
		finally
		{
			// The source is disposed last, so a handler that throws still releases it and a source that throws leaves the controller torn down.
			_contextSource.Dispose();
		}
	}

	/// <summary>
	/// Returns the one-based document lines an indicator must mark: the line the caret
	/// was on when the actions were published, while actions are available, otherwise nothing.
	/// </summary>
	/// <returns>
	/// The cached indicator lines; the returned list is a read-only view of the controller's own state.
	/// </returns>
	public IReadOnlyList<int> GetMarkedLineNumbers() => _markedLineNumbersView;

	private void HandleContextChanged(object? sender, EventArgs e) => HandleContextChanged();

	private void HandleDocumentReplaced(object? sender, EventArgs e)
	{
		if (_lifetime.IsDisposed)
			return;

		_dispatcher.VerifyAccess();

		ClearState();
		HandleContextChanged();
	}

	private void HandleContextChanged()
	{
		if (_lifetime.IsDisposed)
			return;

		// The handler reads the source and changes the published state, which only the dispatcher's thread may do.
		_dispatcher.VerifyAccess();

		// Pending work belongs to the previous context: a cooperative host is asked to stop early and
		// the completed result cannot be published after this point.
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		// A published indicator whose line has moved off the caret line is stale immediately;
		// movement inside the same line keeps it until the refreshed request replaces or clears it.
		if (HasActions && (_contextSource.CaretLineNumber ?? 0) != _indicatorLineNumber)
			ClearState();

		ScheduleRequest();
	}

	private void ScheduleRequest() => _debouncer.Arm(() => _ = RequestActionsAsync(CodeActionTriggerKind.Automatic, CancellationToken.None));

	private async Task RequestActionsAsync(CodeActionTriggerKind triggerKind, CancellationToken cancellationToken)
	{
		if (_lifetime.IsDisposed)
			return;

		// The attempt supersedes any request that is still outstanding before the host request builder can
		// veto or fail: a request that stayed current could otherwise publish after this attempt already
		// replaced or cleared the state. The gate supersedes on admission, so claiming the slot up
		// front also covers the paths that conclude without admitting a replacement request.
		_lifetime.CancelAndInvalidate();

		// The attempt starts a new generation before it reads the context, so a context change or a document replacement
		// that lands while the request builder runs, or while the provider works, makes this attempt stale.
		int generation = _lifetime.AdvanceGeneration();

		bool failureReported = false;
		bool requestAdmitted = false;

		try
		{
			// The capture validates the caret and selection and can throw, so it runs inside the contained region: on the
			// fire-and-forget debounced path a validation failure would otherwise escape as an unobserved fault instead of
			// clearing the state and logging.
			CodeActionEditorContext? context = _contextSource.Capture();

			if (context is null)
			{
				ClearIfCurrent(generation);
				return;
			}

			if (
				!CallbackContainment.TryRun(
					callback: () => _buildRequest(context),
					reportFault: ReportHostCallbackFault,
					result: out CodeActionRequest? request
				)
			)
			{
				ClearIfCurrent(generation);
				return;
			}

			if (request is not CodeActionRequest providerRequest)
			{
				ClearIfCurrent(generation);
				return;
			}

			// The host states a trigger kind only when it knows better, such as a menu it opened itself; the controller knows the rest.
			providerRequest = providerRequest.TriggerKind is null ? providerRequest with { TriggerKind = triggerKind } : providerRequest;

			// A context change or a document replacement during the capture or the request builder made this attempt stale. The change
			// already scheduled its own refresh, and admitting the attempt would only supersede a newer request.
			if (!_lifetime.IsCurrent(generation))
				return;

			// The gate cancels a request that a newer one supersedes, and discards its results. The publish marshals to the
			// dispatcher explicitly, because the gate runs its callbacks on the captured synchronization context only when one
			// exists, so the currency check and the publish stay one step. A failure reaches its callback only while this request
			// owns the slot, so a superseded failure cannot clear the newer state.
			requestAdmitted = true;

			RequestOutcome outcome = await _lifetime
				.RunAsync(
					state: providerRequest,
					computeAsync: _provider.GetCodeActionsAsync,

					apply: actions =>
						_dispatcher.Invoke(() =>
						{
							if (_lifetime.IsCurrent(generation))
								PublishActions(actions, context);
						}),

					onFailure: exception =>
					{
						failureReported = true;
						LogRequestFailed(_logger, exception);

						_dispatcher.Invoke(() => ClearIfCurrent(generation));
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
			// A superseded request reports cancellation, not a failure; the superseding context has
			// already scheduled its own refresh.
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			if (_lifetime.IsDisposed || failureReported)
				return;

			// A failure of the request itself was either reported by the failure callback (which also
			// cleared the state) or belongs to a superseded request, which only leaves its log entry.
			LogRequestFailed(_logger, exception);

			// A failure raised before the request was admitted (a context-validation failure) is not
			// routed through the gate's failure callback, which reports only admitted requests; the
			// previous snapshot would otherwise stay published. Clear it through the same currency guard
			// the callback uses. A failure raised after admission belongs to an admitted request and only
			// leaves its log entry.
			if (requestAdmitted)
				return;

			_dispatcher.Invoke(() => ClearIfCurrent(generation));
		}
	}

	private async Task<CodeActionRunOutcome> RunCoreAsync(CodeAction action, CancellationToken cancellationToken)
	{
		// The disposal of the controller cancels the resolver, the hook and the runner, and so does the caller's own token.
		using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.LifetimeToken);
		CancellationToken linkedToken = linkedCancellation.Token;

		// A submenu has nothing of its own to run; its children do.
		if (action.Children.Count > 0)
		{
			LogNotResolved(_logger, CutForLog(action.Title));
			return CodeActionRunOutcome.NotResolved;
		}

		// The text is read before anything awaits, so a publication that replaces the actions while the provider works cannot change it.
		if (OfferedTextOf(action) is not { } offeredText || !EditorHolds(offeredText))
		{
			LogStale(_logger, CutForLog(action.Title));
			return CodeActionRunOutcome.Stale;
		}

		ICodeActionResolver? resolver = action.Edit is null && action.Data is not null ? _provider as ICodeActionResolver : null;
		CodeAction resolved = action;

		if (resolver is not null)
		{
			try
			{
				resolved = await resolver.ResolveAsync(action, linkedToken).ConfigureAwait(true);
			}
			catch (OperationCanceledException) when (IsStopped(linkedToken))
			{
				return CodeActionRunOutcome.Canceled;
			}
			catch (Exception exception)
			{
				LogRequestFailed(_logger, exception);
				return CodeActionRunOutcome.NotResolved;
			}

			if (IsStopped(linkedToken))
				return CodeActionRunOutcome.Canceled;

			// The user can type while the provider computes the edit, and the edit addresses the text the action was offered for.
			if (!EditorHolds(offeredText))
			{
				LogStale(_logger, CutForLog(action.Title));
				return CodeActionRunOutcome.Stale;
			}
		}

		// An action without an edit and without a command has nothing for the hook or the runner to do.
		if (resolved.Edit is null && resolved.Command is null)
		{
			LogNotResolved(_logger, CutForLog(action.Title));
			return CodeActionRunOutcome.NotResolved;
		}

		if (resolved.Edit is { } edit && await ApplyEditAsync(edit, action, linkedToken).ConfigureAwait(true) is { } failure)
			return failure;

		if (resolved.Command is not { } command)
			return CodeActionRunOutcome.Completed;

		// A provider that cannot run commands leaves an action that only has one with nothing to do. An edit it did apply stands,
		// but the command did not run, so the action did not complete and the outcome says so.
		if (_provider is not ICodeActionCommandRunner runner)
		{
			if (resolved.Edit is not null)
			{
				LogCommandNotRun(_logger, CutForLog(command.Name), CutForLog(action.Title));
				return CodeActionRunOutcome.CommandFailed;
			}

			LogNotResolved(_logger, CutForLog(action.Title));
			return CodeActionRunOutcome.NotResolved;
		}

		if (IsStopped(linkedToken))
			return CodeActionRunOutcome.Canceled;

		try
		{
			if (await runner.TryRunAsync(command, linkedToken).ConfigureAwait(true))
				return CodeActionRunOutcome.Completed;

			LogCommandNotRun(_logger, CutForLog(command.Name), CutForLog(action.Title));
			return CodeActionRunOutcome.CommandFailed;
		}
		catch (OperationCanceledException) when (IsStopped(linkedToken))
		{
			return CodeActionRunOutcome.Canceled;
		}
		catch (Exception exception)
		{
			LogRequestFailed(_logger, exception);
			return CodeActionRunOutcome.CommandFailed;
		}
	}

	// Hands the edit of the action to the host with the linked token of the run, and reports why the run must end, or null when the host applied the edit.
	private async Task<CodeActionRunOutcome?> ApplyEditAsync(WorkspaceEdit edit, CodeAction action, CancellationToken cancellationToken)
	{
		bool applied;

		try
		{
			applied = await _applyEditAsync(edit, cancellationToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (IsStopped(cancellationToken))
		{
			return CodeActionRunOutcome.Canceled;
		}
		catch (Exception exception)
		{
			LogHostCallbackFailed(_logger, exception);
			return CodeActionRunOutcome.HookFailed;
		}

		if (applied)
			return null;

		// A hook that stopped because of the cancellation did not refuse the edit.
		if (IsStopped(cancellationToken))
			return CodeActionRunOutcome.Canceled;

		LogEditRefused(_logger, CutForLog(action.Title));
		return CodeActionRunOutcome.EditRefused;
	}

	// A run ends as Canceled, not with an exception (C21), when its linked token says that the caller canceled it or the controller was disposed.
	private bool IsStopped(CancellationToken cancellationToken) => _lifetime.IsDisposed || cancellationToken.IsCancellationRequested;

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);

	// An action addresses the text of the context its request was built from, and only the published set still has such a context behind it.
	private string? OfferedTextOf(CodeAction action) => _publishedContext is { } context && Offers(Actions, action) ? context.GetText() : null;

	// A published action is one of the set or a descendant of one, because the user chooses an item of a submenu as readily as a top-level item.
	private static bool Offers(IReadOnlyList<CodeAction> actions, CodeAction action)
	{
		for (int i = 0; i < actions.Count; i++)
		{
			if (actions[i].Equals(action) || Offers(actions[i].Children, action))
				return true;
		}

		return false;
	}

	private bool EditorHolds(string offeredText)
	{
		try
		{
			return _contextSource.Capture() is { } current && string.Equals(current.GetText(), offeredText, StringComparison.Ordinal);
		}
		catch (Exception exception)
		{
			// A source that cannot report its text cannot vouch for the action, so the action is refused.
			LogHostCallbackFailed(_logger, exception);
			return false;
		}
	}

	// An attempt that a newer request, a context change, or a document replacement made stale changes nothing: whatever made it stale owns the state.
	private void ClearIfCurrent(int generation)
	{
		if (_lifetime.IsCurrent(generation))
			ClearState();
	}

	private void PublishActions(IReadOnlyList<CodeAction>? actions, CodeActionEditorContext context)
	{
		// A misbehaving host delegate must not corrupt the published state or crash the dispatch pass.
		if (actions is null)
		{
			ClearState();
			return;
		}

		List<CodeAction> usable = [];

		for (int index = 0; index < actions.Count; index++)
		{
			CodeAction? action = actions[index];

			if (action is not null)
				usable.Add(action);
		}

		if (usable.Count == 0)
		{
			ClearState();
			return;
		}

		// The published snapshot is wrapped read-only so a caller that downcasts it cannot mutate the controller's state, and each publish
		// creates a new wrapper, so a presenter tells a replaced set from the one it shows by reference.
		Actions = usable.AsReadOnly();
		HasActions = true;

		_publishedContext = context;
		_indicatorLineNumber = _contextSource.CaretLineNumber ?? 0;

		_markedLineNumbers.Clear();

		if (_indicatorLineNumber > 0)
			_markedLineNumbers.Add(_indicatorLineNumber);

		Changed?.Invoke(this, EventArgs.Empty);
	}

	private static string CutForLog(string text) => TextTruncator.Truncate(text, TextTruncator.MaxLoggedCharacters);

	private void ClearState()
	{
		bool raisedChange = HasActions || _markedLineNumbers.Count > 0;

		Actions = [];
		HasActions = false;

		_publishedContext = null;
		_indicatorLineNumber = 0;

		_markedLineNumbers.Clear();

		if (raisedChange)
			Changed?.Invoke(this, EventArgs.Empty);
	}
}
