using System.Diagnostics;

namespace Nickelony.Toolkit.Commands;

/// <summary>Runs the commands of a catalog for a request and reports how each run ended.</summary>
/// <remarks>
/// <para>
/// A run binds the JSON arguments of the request to the arguments record of the command, starts its handler, and ends in a
/// <see cref="CommandRunResult"/>. No outcome is an exception: a command that is missing, unavailable or failing, and arguments that do not
/// bind, all come back as a result, so a caller that cannot handle an exception, such as a key press, never sees one.
/// </para>
/// <para>
/// The runner holds no queue, so runs overlap when their callers do. With <see cref="CommandRunnerOptions.Dispatcher"/> set, a handler starts on the
/// dispatcher thread whichever thread calls. A caller on the dispatcher thread runs inline and must not block that thread on the returned task,
/// because the run may need the thread again to close its undo step.
/// </para>
/// </remarks>
public sealed class CommandRunner
{
	private readonly ICommandCatalog _catalog;
	private readonly CommandRunnerOptions _options;

	/// <param name="catalog">The commands the runner can run.</param>
	/// <param name="options">The dispatcher and the undo history of the host, or <see langword="null"/> for <see cref="CommandRunnerOptions.Default"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="catalog"/> is <see langword="null"/>.</exception>
	public CommandRunner(ICommandCatalog catalog, CommandRunnerOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(catalog);

		_catalog = catalog;
		_options = options ?? CommandRunnerOptions.Default;
	}

	/// <summary>Raised once for every run of <see cref="Run"/> and <see cref="RunAsync"/>, after its result is final, whatever the outcome.</summary>
	/// <remarks>
	/// <para>
	/// The event is the log panel, the macro recorder and the audit trail of the host: it carries the request, which prints to the text form and
	/// parses back, and the result. It also reports the failure of a key press, which has no other way to observe one.
	/// </para>
	/// <para>
	/// With a dispatcher, the event is raised on the dispatcher thread, after the undo step has closed, for every outcome, including a request that
	/// ends before its handler starts. A dispatcher that refuses the visit makes the runner raise it on the thread that finished the run, and so
	/// does a runner with no dispatcher. The event is raised before the task of <see cref="RunAsync"/> completes.
	/// </para>
	/// <para>
	/// A subscriber that throws changes no result and reaches no caller. The runner contains the exception, writes it to
	/// <see cref="Trace.TraceError(string)"/>, and goes on to the next subscriber. Runs overlap, so subscribers may be called from several threads
	/// at once when there is no dispatcher.
	/// </para>
	/// </remarks>
	public event EventHandler<RanEventArgs>? Ran;

	/// <summary>Runs a command and reports how the run ended.</summary>
	/// <param name="request">The command id and its arguments.</param>
	/// <param name="cancellationToken">A token that can cancel the run.</param>
	/// <returns>
	/// The result of the run. The task never faults, and it reports <see cref="CommandRunOutcome.Canceled"/> when the token is canceled before the
	/// handler starts or while it runs.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public Task<CommandRunResult> RunAsync(CommandRunRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunCoreAsync(request, cancellationToken);
	}

	/// <summary>Starts a command and returns without waiting for it, for a key or a menu that cannot await.</summary>
	/// <param name="request">The command id and its arguments.</param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A failure of the command never reaches the caller, whether the handler throws at once or after an await. The run reports it through
	/// <see cref="Ran"/>. A handler that completes without awaiting has finished, and <see cref="Ran"/> has been raised, when the method returns.
	/// </remarks>
	public void Run(CommandRunRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		_ = RunCoreAsync(request, CancellationToken.None);
	}

	private async Task<CommandRunResult> RunCoreAsync(CommandRunRequest request, CancellationToken cancellationToken)
	{
		CommandRunState? run = null;

		try
		{
			if (cancellationToken.IsCancellationRequested)
				return await EndAsync(request, new CommandRunResult(CommandRunOutcome.Canceled, Message: "The run was canceled before it started."), viaDispatcher: true).ConfigureAwait(false);

			if (!_catalog.TryGetDescriptor(request.CommandId, out CommandDescriptor? descriptor))
			{
				return await EndAsync(
						request,
						new CommandRunResult(CommandRunOutcome.NotFound, Message: $"No command has the id '{request.CommandId}'."),
						viaDispatcher: true
					)
					.ConfigureAwait(false);
			}

			if (!descriptor.TryBindArguments(request.Arguments, out object? arguments, out string? invalid))
				return await EndAsync(request, new CommandRunResult(CommandRunOutcome.InvalidArguments, Message: invalid), viaDispatcher: true).ConfigureAwait(false);

			run = new CommandRunState(descriptor, arguments, _options, result => RaiseRan(request, result), cancellationToken);

			try
			{
				if (_options.Dispatcher is { } dispatcher)
					await dispatcher.InvokeAsync(run.Start).ConfigureAwait(false);
				else
					run.Start();
			}
			catch (Exception exception) when (!run.HasStarted)
			{
				// Only the dispatcher can fail before the run starts, as it does while it shuts down, and then no handler has run. The dispatcher
				// has refused already, so the event is raised without asking it again.
				var refused = new CommandRunResult(
					CommandRunOutcome.Unavailable,
					Message: $"The dispatcher refused the work, so the command did not start: {exception.Message}"
				);

				return await EndAsync(request, refused, viaDispatcher: false).ConfigureAwait(false);
			}

			return await run.FinishAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			// The run contains every fault, so a key press that started it has nothing to catch.
			return run?.Result ?? await EndAsync(request, new CommandRunResult(CommandRunOutcome.Failed, Message: exception.Message, Exception: exception), viaDispatcher: false).ConfigureAwait(false);
		}
	}

	// Ends a run that never reached its handler. The event still fires on the dispatcher thread, so a subscriber sees one thread for every outcome.
	private async Task<CommandRunResult> EndAsync(CommandRunRequest request, CommandRunResult result, bool viaDispatcher)
	{
		if (!viaDispatcher || _options.Dispatcher is not { } dispatcher)
		{
			RaiseRan(request, result);
			return result;
		}

		bool raised = false;

		try
		{
			await dispatcher
				.InvokeAsync(() =>
				{
					raised = true;
					RaiseRan(request, result);
				})
				.ConfigureAwait(false);
		}
		catch (Exception) when (!raised)
		{
			// A dispatcher that refuses the visit leaves the event to the thread that finished the run.
			RaiseRan(request, result);
		}

		return result;
	}

	// Each subscriber is contained on its own, so one that throws neither changes the result nor hides the run from the next subscriber.
	private void RaiseRan(CommandRunRequest request, CommandRunResult result)
	{
		if (Ran is not { } subscribers)
			return;

		var args = new RanEventArgs(request, result);

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler<RanEventArgs>)subscriber;

			CallbackContainment.TryRun(() => handler(this, args), static exception => Trace.TraceError($"A subscriber of CommandRunner.Ran threw: {exception}"));
		}
	}
}
