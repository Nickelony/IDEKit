using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>Runs the commands of a catalog for a request and reports how each run ended.</summary>
/// <remarks>
/// No outcome is an exception, so a caller that cannot handle one, such as a key press,
/// never sees one. The runner holds no queue, so runs overlap when their callers do. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#threads-and-the-dispatcher">commands guide</see>
/// owns the rules of threads, cancellation and the dispatcher.
/// </remarks>
public sealed class CommandRunner
{
	private readonly CommandRunnerOptions _options;
	private readonly CallbackContext _context = CallbackContext.Capture();
	private readonly HashSet<string> _singleRunsUnderWay = new(StringComparer.Ordinal);

	/// <summary>Creates a runner for the commands of a catalog.</summary>
	/// <param name="catalog">The commands the runner can run.</param>
	/// <param name="options">
	/// The dispatcher and the undo history of the host,
	/// or <see langword="null"/> for <see cref="CommandRunnerOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="catalog"/> is <see langword="null"/>.</exception>
	public CommandRunner(ICommandCatalog catalog, CommandRunnerOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(catalog);

		Catalog = catalog;
		_options = options ?? CommandRunnerOptions.Default;
	}

	/// <summary>The commands the runner can run, so a surface that lists them lists exactly what runs.</summary>
	public ICommandCatalog Catalog { get; }

	/// <summary>
	/// Runs a callback on the thread that runs handlers, or on the calling thread when the runner has no dispatcher,
	/// and completes after it ran.
	/// </summary>
	/// <param name="callback">The callback to run.</param>
	/// <param name="cancellationToken">A token that can cancel the call before the callback runs.</param>
	/// <returns>
	/// A task that completes after the callback ran, or faults with its exception. A dispatcher that has shut
	/// down faults the task and never runs the callback, and a token that is canceled before the callback runs skips it
	/// and cancels the task.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A component that asks the user something for a run, such as the approval of the agent bridge, calls its host
	/// through this method, because the host shows a dialog on the thread of its handlers. Without a dispatcher, a token
	/// that is canceled at the call returns a canceled task before the callback.
	/// </remarks>
	public Task InvokeOnHandlerThreadAsync(Action callback, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(callback);

		if (_options.Dispatcher is { } dispatcher)
			return dispatcher.InvokeAsync(callback, cancellationToken);

		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled(cancellationToken);

		try
		{
			callback();
			return Task.CompletedTask;
		}
		catch (Exception exception)
		{
			return Task.FromException(exception);
		}
	}

	/// <summary>
	/// Queues a callback to run on the thread that runs handlers once the current turn of that thread ended, or runs it at once on
	/// the calling thread when the runner has no dispatcher.
	/// </summary>
	/// <param name="callback">The callback to run.</param>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A component that does work for each of many changes that come in one turn queues it here once instead, so the work
	/// runs once after the turn. A dispatcher that has shut down never runs the callback. The call reports nothing of the
	/// callback: with a dispatcher, an exception of it reaches the unhandled-exception path of the dispatcher, and without
	/// one, the callback runs at once and its exception reaches the caller, so a callback that must not throw contains its
	/// own faults.
	/// </remarks>
	public void PostToHandlerThread(Action callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		if (_options.Dispatcher is { } dispatcher)
			dispatcher.Post(callback);
		else
			callback();
	}

	/// <summary>
	/// Raised once for every run whose command was found and whose arguments bound, before the availability check,
	/// the undo step and the handler.
	/// </summary>
	/// <remarks>
	/// With a dispatcher the event is raised on its thread, in the same visit
	/// that starts the handler. The availability check and the undo step follow the event, so a run without arguments
	/// that the check refuses raises <see cref="CommandRunStarted"/> and then <see cref="CommandRunCompleted"/>. A run
	/// that ends before the runner starts it, such as one with an unknown command, invalid arguments, a busy single-run
	/// command or a token canceled at the call, raises only <see cref="CommandRunCompleted"/>. A subscriber that throws
	/// changes no run, and its exception goes to <see cref="CommandRunnerOptions.ReportFault"/>.
	/// </remarks>
	public event EventHandler<CommandRunStartedEventArgs>? CommandRunStarted;

	/// <summary>
	/// Raised once for every run
	/// of <see cref="Start"/> and <see cref="RunAsync(CommandRunRequest, CancellationToken)"/>,
	/// after its result is final, whatever the outcome.
	/// </summary>
	/// <remarks>
	/// With a dispatcher the event is raised on its thread. A subscriber that throws
	/// changes no result, and its exception goes to <see cref="CommandRunnerOptions.ReportFault"/>. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#commandruncompleted-the-single-history">commands guide</see>
	/// owns the rest.
	/// </remarks>
	public event EventHandler<CommandRunCompletedEventArgs>? CommandRunCompleted;

	/// <summary>
	/// Raised after the host called <see cref="RaiseCommandStateChanged"/>, and by the runner when a single-run
	/// command starts or ends.
	/// </summary>
	/// <remarks>
	/// A surface reads the availability and the checked state again. With a dispatcher the event is raised on its
	/// thread, and without one on the thread of the caller of <see cref="RaiseCommandStateChanged"/> or, for a
	/// single-run command (<see cref="CommandDescriptor.IsSingleRun"/>), on the thread of the run when it starts or
	/// ends. It runs in the execution context that the runner was made in, so the checks that a surface asks read no
	/// <see cref="AsyncLocal{T}"/> of the run or the caller that changed the state. A subscriber that throws changes
	/// nothing, and its exception goes to <see cref="CommandRunnerOptions.ReportFault"/>.
	/// </remarks>
	public event EventHandler<CommandStateChangedEventArgs>? CommandStateChanged;

	/// <summary>
	/// Tells whether a run that sends no arguments can start now, which is the question a key, a menu item
	/// and a palette entry ask.
	/// </summary>
	/// <param name="commandId">The id of the command.</param>
	/// <returns>
	/// <see langword="true"/> when the catalog holds the command, a request without arguments binds
	/// (<see cref="CommandDescriptor.BindsWithoutArguments"/>), and <see cref="GetUnavailableReason"/> names no reason,
	/// which an unsupported command always does (<see cref="IsSupported"/>); otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The caller is on the dispatcher thread, because the check reads host state. A key that this method
	/// refuses is not consumed, whether the command is dimmed or unsupported. A check that throws counts
	/// as <see langword="true"/>, so the run starts and reports the fault as <see cref="CommandRunOutcome.Failed"/>
	/// through <see cref="CommandRunCompleted"/> instead of the stroke falling through.
	/// </remarks>
	public bool CanRun(string commandId)
	{
		ArgumentNullException.ThrowIfNull(commandId);

		return Catalog.TryGetDescriptor(commandId, out CommandDescriptor? descriptor)
			&& descriptor.BindsWithoutArguments
			&& ReadState(descriptor).CanRun;
	}

	/// <summary>
	/// Tells why a run that sends no arguments cannot start now, which a menu item and a palette entry show
	/// beside the dimmed command.
	/// </summary>
	/// <param name="commandId">The id of the command.</param>
	/// <returns>
	/// The reason, which is, in this order, a sentence that says the context does not support
	/// an unsupported command (<see cref="IsSupported"/>), a sentence that says so for a single-run command
	/// (<see cref="CommandDescriptor.IsSingleRun"/>) that is under way, or the availability check of the descriptor;
	/// <see langword="null"/> when the command can start or the catalog lacks it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The caller is on the dispatcher thread, because the check reads host state. A check that throws
	/// counts as available, as for <see cref="CanRun"/>.
	/// </remarks>
	public string? GetUnavailableReason(string commandId)
	{
		ArgumentNullException.ThrowIfNull(commandId);
		return Catalog.TryGetDescriptor(commandId, out CommandDescriptor? descriptor) ? ReadState(descriptor).UnavailableReason : null;
	}

	/// <summary>
	/// Reads, in one pass, whether the context supports a command, whether a run with no arguments can start
	/// now and why not, which is what a menu item and a palette entry show.
	/// </summary>
	/// <param name="commandId">The id of the command.</param>
	/// <returns>
	/// The three answers of <see cref="IsSupported"/>, <see cref="CanRun"/> and <see cref="GetUnavailableReason"/>,
	/// which agree with them. A command that the catalog lacks is neither supported nor runnable and names no reason.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The support check and the availability check each run at most once, so a surface that reads every command
	/// on every refresh asks a host check once for each, and not once for each of the three questions. The caller
	/// is on the dispatcher thread, because the checks read host state. A check that throws counts as available,
	/// as for <see cref="CanRun"/>.
	/// </remarks>
	public CommandAvailabilityState GetAvailabilityState(string commandId)
	{
		ArgumentNullException.ThrowIfNull(commandId);

		if (!Catalog.TryGetDescriptor(commandId, out CommandDescriptor? descriptor))
			return default;

		CommandAvailabilityState state = ReadState(descriptor);

		return state with { CanRun = state.CanRun && descriptor.BindsWithoutArguments };
	}

	/// <summary>
	/// Tells whether the current document or context can ever run a command, which a menu, a toolbar and the command
	/// palette ask to hide the commands it cannot.
	/// </summary>
	/// <param name="commandId">The id of the command.</param>
	/// <returns>
	/// <see langword="true"/> when the catalog holds the command and it declares no support check
	/// (<see cref="CommandDescriptor.WithSupport"/>) or the check says it is supported; <see langword="false"/>
	/// when the check says the context never can run it or the catalog lacks the command.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An unsupported command is hidden, where one that is only unavailable
	/// for now (<see cref="GetUnavailableReason"/>) stays listed and dimmed. The caller is on the dispatcher
	/// thread, because the check reads host state. A check that throws counts as <see langword="true"/>,
	/// as for <see cref="CanRun"/>.
	/// </remarks>
	public bool IsSupported(string commandId)
	{
		ArgumentNullException.ThrowIfNull(commandId);
		return Catalog.TryGetDescriptor(commandId, out CommandDescriptor? descriptor) && IsSupportedOrFaulted(descriptor);
	}

	/// <summary>
	/// Tells the surfaces that the support, the availability or the checked state of a command changed.
	/// </summary>
	/// <param name="commandId">
	/// The id of the command that changed, or <see langword="null"/> when any command may have.
	/// </param>
	/// <remarks>
	/// The availability check and the checked state are polled, so nothing else tells a menu
	/// that a host state changed. Any thread may call it. A call from another thread posts the event to the dispatcher
	/// and returns at once; a call on the dispatcher thread, or on a runner with no dispatcher, runs the subscribers
	/// before it returns.
	/// </remarks>
	public void RaiseCommandStateChanged(string? commandId = null)
	{
		if (CommandStateChanged is null)
			return;

		var args = new CommandStateChangedEventArgs(commandId);

		if (_options.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
		{
			try
			{
				dispatcher.Post(() => InvokeCommandStateChanged(args));
			}
			catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException)
			{
				// A dispatcher that has shut down has no surface left to tell.
			}

			return;
		}

		InvokeCommandStateChanged(args);
	}

	/// <summary>Runs a command and reports how the run ended.</summary>
	/// <param name="request">The command id and its arguments.</param>
	/// <param name="cancellationToken">A token that can cancel the run.</param>
	/// <returns>
	/// The result of the run. The task never faults, and it reports <see cref="CommandRunOutcome.Canceled"/>
	/// when the token, or a cancel request of the <see cref="CommandRunnerOptions.OperationTracker"/>, cancels the run
	/// before the handler starts or while it runs.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Without a dispatcher, the task is already complete when the call returns if the handler never awaits,
	/// so a caller that cannot await reads the result at once.
	/// </remarks>
	public Task<CommandRunResult> RunAsync(CommandRunRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunCoreAsync(request, progress: null, batch: null, cancellationToken);
	}

	/// <summary>
	/// Runs a command, reports how the run ended and passes on what the handler reports along the way.
	/// </summary>
	/// <param name="request">The command id and its arguments.</param>
	/// <param name="progress">
	/// Receives each <see cref="CommandContext.Report"/> of the handler,
	/// in the order the handler made them, on the thread that made them. The tracked operation of the run,
	/// when <see cref="CommandRunnerOptions.OperationTracker"/> is set, receives the same reports.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the run.</param>
	/// <returns>
	/// The result of the run, as <see cref="RunAsync(CommandRunRequest, CancellationToken)"/> returns it.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or <paramref name="progress"/> is <see langword="null"/>.
	/// </exception>
	public Task<CommandRunResult> RunAsync(
		CommandRunRequest request,
		IProgress<CommandProgress> progress,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(progress);

		return RunCoreAsync(request, progress, batch: null, cancellationToken);
	}

	/// <summary>
	/// Whether the runner can run a batch, which it can when <see cref="CommandRunnerOptions.BeginBatchUndo"/> and
	/// <see cref="CommandRunnerOptions.BeginUndoGroup"/> are set.
	/// </summary>
	/// <remarks>
	/// A surface that offers batches, such as the batch tool of the agent bridge, asks first, so a host without an undo
	/// history that can take a batch back never offers one.
	/// </remarks>
	public bool SupportsBatches => _options is { BeginBatchUndo: not null, BeginUndoGroup: not null };

	/// <summary>
	/// Runs several commands in order as one undo step that is kept whole or not at all, and reports how the batch ended.
	/// </summary>
	/// <param name="request">The runs, the name of the step and whether the batch is a preview.</param>
	/// <param name="cancellationToken">A token that can cancel the batch; a canceled run takes the batch back.</param>
	/// <returns>The result of the batch. The task never faults.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The runner checks first that every request names a command and that its arguments bind, so a batch with such a fault
	/// runs nothing. It then opens the step through <see cref="CommandRunnerOptions.BeginBatchUndo"/>, and makes each run as
	/// <see cref="RunAsync(CommandRunRequest, CancellationToken)"/> does, with the same events and checks.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The first run that does not complete ends the batch, and the runner takes back the runs before it. A preview
	/// (<see cref="CommandBatchRequest.Preview"/>) is taken back after its last run, so no command needs a dry run of its own.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A query in a batch reads the state that the runs before it left, and has nothing to take back.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public Task<CommandBatchResult> RunBatchAsync(CommandBatchRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunBatchCoreAsync(request, progress: null, cancellationToken);
	}

	/// <summary>
	/// Runs a batch as <see cref="RunBatchAsync(CommandBatchRequest, CancellationToken)"/> does, and passes on what the
	/// handlers of its runs report along the way.
	/// </summary>
	/// <param name="request">The runs, the name of the step and whether the batch is a preview.</param>
	/// <param name="progress">
	/// Receives each <see cref="CommandContext.Report"/> of every run of the batch, as
	/// <see cref="RunAsync(CommandRunRequest, IProgress{CommandProgress}, CancellationToken)"/> passes them on.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the batch; a canceled run takes the batch back.</param>
	/// <returns>The result of the batch. The task never faults.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or <paramref name="progress"/> is <see langword="null"/>.
	/// </exception>
	public Task<CommandBatchResult> RunBatchAsync(
		CommandBatchRequest request,
		IProgress<CommandProgress> progress,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(progress);

		return RunBatchCoreAsync(request, progress, cancellationToken);
	}

	/// <summary>Starts a command and returns without waiting for it, for a key or a menu that cannot await.</summary>
	/// <param name="request">The command id and its arguments.</param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A failure of the command never reaches the caller,
	/// whether the handler throws at once or after an await. <see cref="Start"/> is fire-and-forget by contract:
	/// <see cref="CommandRunCompleted"/> is the one channel that reports the result, and the run takes no token,
	/// so a caller that needs to cancel awaits <see cref="RunAsync(CommandRunRequest, CancellationToken)"/>
	/// with a token it owns. On the dispatcher thread, or on a runner without a dispatcher, a handler that completes
	/// without awaiting has finished, and <see cref="CommandRunCompleted"/> has been raised, when the method returns.
	/// From another thread the handler starts later on the dispatcher thread, so code that needs the effect
	/// awaits <see cref="RunAsync(CommandRunRequest, CancellationToken)"/>.
	/// </remarks>
	public void Start(CommandRunRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		_ = RunCoreAsync(request, progress: null, batch: null, CancellationToken.None);
	}

	// A JSON null is no arguments, and neither is an empty object for a command whose schema has no members, such as a command with no
	// arguments or a preset, because nothing is left for its handler to decide: an agent that sends {} asks what a key asks.
	private static bool SendsArguments(CommandDescriptor descriptor, JsonElement? arguments)
	{
		return arguments switch
		{
			null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => false,
			{ ValueKind: JsonValueKind.Object } given when descriptor.TakesNoMembers => given.EnumerateObject().Any(),
			_ => true,
		};
	}

	private static bool IsSupportedOrFaulted(CommandDescriptor descriptor)
	{
		try
		{
			return descriptor.IsSupported();
		}
		catch (Exception)
		{
			// The run asks the check again and reports its fault through CommandRunCompleted, where the host reads every failure.
			return true;
		}
	}

	// Each check of the host runs once: the support check first, since an unsupported command is never a busy or an unavailable one.
	private CommandAvailabilityState ReadState(CommandDescriptor descriptor)
	{
		bool isSupported = IsSupportedOrFaulted(descriptor);
		string? reason = isSupported ? FindUnavailableReason(descriptor) : descriptor.DescribeUnsupported();

		return new CommandAvailabilityState(isSupported, CanRun: reason is null, reason);
	}

	private string? FindUnavailableReason(CommandDescriptor descriptor)
	{
		if (descriptor.IsSingleRun && IsUnderWay(descriptor.Id))
			return DescribeBusy(descriptor);

		try
		{
			return descriptor.GetUnavailableReason();
		}
		catch (Exception)
		{
			// The run asks the check again and reports its fault through CommandRunCompleted, where the host reads every failure.
			return null;
		}
	}

	private static string DescribeBusy(CommandDescriptor descriptor) => $"'{descriptor.Title ?? descriptor.Id}' is already running.";

	private bool IsUnderWay(string id)
	{
		lock (_singleRunsUnderWay)
			return _singleRunsUnderWay.Contains(id);
	}

	private bool TryEnterSingleRun(string id)
	{
		lock (_singleRunsUnderWay)
			return _singleRunsUnderWay.Add(id);
	}

	private void LeaveSingleRun(string id)
	{
		lock (_singleRunsUnderWay)
			_singleRunsUnderWay.Remove(id);

		RaiseCommandStateChanged(id);
	}

	private async Task<CommandRunResult> RunCoreAsync(
		CommandRunRequest request,
		IProgress<CommandProgress>? progress,
		CommandBatchRequest? batch,
		CancellationToken cancellationToken
	)
	{
		CommandRunState? run = null;
		OperationHandle? operation = null;
		CancellationTokenSource? linked = null;
		string? singleRunId = null;

		// The single-run claim ends with the run, before CommandRunCompleted is raised, so a subscriber of it can start the command again.
		void ReleaseSingleRun()
		{
			if (Interlocked.Exchange(ref singleRunId, null) is { } held)
				LeaveSingleRun(held);
		}

		try
		{
			if (cancellationToken.IsCancellationRequested)
			{
				return await EndAsync(
						request,
						new CommandRunResult(CommandRunOutcome.Canceled, message: "The run was canceled before it started."),
						viaDispatcher: true,
						batch
					)
					.ConfigureAwait(false);
			}

			if (!Catalog.TryGetDescriptor(request.CommandId, out CommandDescriptor? descriptor))
			{
				return await EndAsync(
						request,
						new CommandRunResult(CommandRunOutcome.NotFound, message: $"No command has the id '{request.CommandId}'."),
						viaDispatcher: true,
						batch
					)
					.ConfigureAwait(false);
			}

			if (!descriptor.TryBindArguments(request.Arguments, out object? arguments, out string? invalid))
			{
				return await EndAsync(request, new CommandRunResult(CommandRunOutcome.InvalidArguments, message: invalid), viaDispatcher: true, batch)
					.ConfigureAwait(false);
			}

			if (descriptor.IsSingleRun)
			{
				if (!TryEnterSingleRun(descriptor.Id))
				{
					return await EndAsync(
							request,
							new CommandRunResult(CommandRunOutcome.Unavailable, message: DescribeBusy(descriptor)),
							viaDispatcher: true,
							batch
						)
						.ConfigureAwait(false);
				}

				singleRunId = descriptor.Id;
				RaiseCommandStateChanged(descriptor.Id);
			}

			// A request without arguments is the one a key, a menu or the palette sends, so the availability check applies to it alone.
			bool sendsArguments = SendsArguments(descriptor, request.Arguments);

			operation = _options.OperationTracker?.Begin(descriptor.Title ?? descriptor.Id, isCancelable: true);
			linked = operation is null ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, operation.Token);

			run = new CommandRunState(
				descriptor,
				arguments,
				sendsArguments,
				isInBatch: batch is not null,
				options: _options,

				onFinished: result =>
				{
					ReleaseSingleRun();
					EndOperation(operation, result);
					RaiseCommandRunCompleted(request, result, batch);
				},

				progress: CommandRunProgress.Create(operation, progress),
				cancellationToken: linked?.Token ?? cancellationToken
			);

			CommandRunState started = run;
			OperationHandle? startedOperation = operation;

			try
			{
				if (_options.Dispatcher is { } dispatcher)
				{
					// The visit ignores the token of the run on purpose: a run that was canceled before it started still raises its events
					// and ends as Canceled through its handler, and a canceled visit would read as a dispatcher that refused the work.
					await dispatcher
						.InvokeAsync(
							() =>
							{
								RaiseCommandRunStarted(request, startedOperation);
								started.Start();
							},

							CancellationToken.None
						)
						.ConfigureAwait(false);
				}
				else
				{
					RaiseCommandRunStarted(request, startedOperation);
					run.Start();
				}
			}
			catch (Exception exception) when (!run.HasStarted)
			{
				// Only the dispatcher can fail before the run starts, as it does while it shuts down, and then no handler has run. The dispatcher
				// has refused already, so the event is raised without asking it again.
				var refused = new CommandRunResult(
					CommandRunOutcome.Unavailable,
					message: $"The dispatcher refused the work, so the command did not start: {exception.Message}"
				);

				ReleaseSingleRun();
				EndOperation(operation, refused);

				return await EndAsync(request, refused, viaDispatcher: false, batch).ConfigureAwait(false);
			}

			return await run.FinishAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			if (run?.Result is { } finished)
				return finished;

			// The run contains every fault, so a key press that started it has nothing to catch. A run that never started ends its operation
			// with the fault, because the disposal would otherwise end it as one that was cut short.
			var failed = new CommandRunResult(CommandRunOutcome.Failed, message: exception.Message, exception: exception);

			ReleaseSingleRun();
			EndOperation(operation, failed);

			return await EndAsync(request, failed, viaDispatcher: false, batch).ConfigureAwait(false);
		}
		finally
		{
			ReleaseSingleRun();

			linked?.Dispose();
			operation?.Dispose();
		}
	}

	private async Task<CommandBatchResult> RunBatchCoreAsync(
		CommandBatchRequest request,
		IProgress<CommandProgress>? progress,
		CancellationToken cancellationToken
	)
	{
		CommandBatchResult result;

		try
		{
			var batch = new CommandBatchRunner(
				Catalog,
				_options,
				runAsync: run => RunCoreAsync(run, progress, request, cancellationToken)
			);

			result = await batch.RunAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			// The batch contains every fault, as a run does, so a caller that cannot handle one never sees one.
			result = new CommandBatchResult(
				CommandRunOutcome.Failed,
				runs: [],
				failedRunIndex: null,
				revert: CommandBatchRevertOutcome.None,
				message: exception.Message,
				exception
			);
		}

		return result;
	}

	// A run that ends before its handler started ends the operation too, so the surface never keeps an operation that nothing runs.
	private static void EndOperation(OperationHandle? operation, CommandRunResult result)
	{
		switch (result.Outcome)
		{
			case CommandRunOutcome.Completed:
				operation?.Complete();
				break;

			case CommandRunOutcome.Canceled:
				operation?.Cancel();
				break;

			default:
				operation?.Fail(result.Message ?? result.Outcome.ToString());
				break;
		}
	}

	// Each subscriber is contained on its own, so one that throws neither changes the run nor hides it from the next subscriber.
	private void RaiseCommandRunStarted(CommandRunRequest request, OperationHandle? operation)
	{
		if (CommandRunStarted is not { } subscribers)
			return;

		var args = new CommandRunStartedEventArgs(request, operation?.Id);

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler<CommandRunStartedEventArgs>)subscriber;
			CallbackContainment.TryRun(() => handler(this, args), ReportSubscriberFault);
		}
	}

	// Ends a run that never reached its handler. The event still fires on the dispatcher thread, so a subscriber sees one thread for every outcome.
	private async Task<CommandRunResult> EndAsync(CommandRunRequest request, CommandRunResult result, bool viaDispatcher, CommandBatchRequest? batch)
	{
		if (!viaDispatcher || _options.Dispatcher is not { } dispatcher)
		{
			RaiseCommandRunCompleted(request, result, batch);
			return result;
		}

		bool raised = false;

		try
		{
			await dispatcher
				.InvokeAsync(() =>
				{
					raised = true;
					RaiseCommandRunCompleted(request, result, batch);
				})
				.ConfigureAwait(false);
		}
		catch (Exception) when (!raised)
		{
			// A dispatcher that refuses the visit leaves the event to the thread that finished the run.
			RaiseCommandRunCompleted(request, result, batch);
		}

		return result;
	}

	// Each subscriber is contained on its own, so one that throws neither changes the result nor hides the run from the next subscriber.
	private void RaiseCommandRunCompleted(CommandRunRequest request, CommandRunResult result, CommandBatchRequest? batch)
	{
		if (CommandRunCompleted is not { } subscribers)
			return;

		var args = new CommandRunCompletedEventArgs(request, result) { Batch = batch };

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler<CommandRunCompletedEventArgs>)subscriber;
			CallbackContainment.TryRun(() => handler(this, args), ReportSubscriberFault);
		}
	}

	// A surface asks for whoever looks at it. In the flow of the run that changed the state, a check would answer for the caller of that run.
	private void InvokeCommandStateChanged(CommandStateChangedEventArgs args)
	{
		if (CommandStateChanged is not { } subscribers)
			return;

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler<CommandStateChangedEventArgs>)subscriber;
			CallbackContainment.TryRun(() => _context.Run(() => handler(this, args)), ReportSubscriberFault);
		}
	}

	private void ReportSubscriberFault(Exception exception)
	{
		if (_options.ReportFault is not { } reportFault)
			return;

		try
		{
			reportFault(exception);
		}
		catch (Exception)
		{
			// A reporter that throws has nowhere left to report to, and a fault of a subscriber must not change the run.
		}
	}
}
