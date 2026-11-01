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
	/// A failure of the command never reaches the caller, whether the handler throws at once or after an await, because the run reports it as a
	/// result that nothing here reads. A handler that completes without awaiting has finished when the method returns.
	/// </remarks>
	public void Run(CommandRunRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		_ = RunCoreAsync(request, CancellationToken.None);
	}

	private async Task<CommandRunResult> RunCoreAsync(CommandRunRequest request, CancellationToken cancellationToken)
	{
		try
		{
			if (cancellationToken.IsCancellationRequested)
				return new CommandRunResult(CommandRunOutcome.Canceled, Message: "The run was canceled before it started.");

			if (!_catalog.TryGetDescriptor(request.CommandId, out CommandDescriptor? descriptor))
				return new CommandRunResult(CommandRunOutcome.NotFound, Message: $"No command has the id '{request.CommandId}'.");

			if (!descriptor.TryBindArguments(request.Arguments, out object? arguments, out string? invalid))
				return new CommandRunResult(CommandRunOutcome.InvalidArguments, Message: invalid);

			var run = new CommandRunState(descriptor, arguments, _options, cancellationToken);

			try
			{
				if (_options.Dispatcher is { } dispatcher)
					await dispatcher.InvokeAsync(run.Start).ConfigureAwait(false);
				else
					run.Start();
			}
			catch (Exception exception) when (!run.HasStarted)
			{
				// Only the dispatcher can fail before the run starts, as it does while it shuts down, and then no handler has run.
				return new CommandRunResult(
					CommandRunOutcome.Unavailable,
					Message: $"The dispatcher refused the work, so the command did not start: {exception.Message}"
				);
			}

			return await run.FinishAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			// The run contains every fault, so a key press that started it has nothing to catch.
			return new CommandRunResult(CommandRunOutcome.Failed, Message: exception.Message, Exception: exception);
		}
	}
}
