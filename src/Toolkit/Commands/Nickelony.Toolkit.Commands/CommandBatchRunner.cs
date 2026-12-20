namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Runs one batch: it checks every request, opens the undo step of the host, makes the runs in order, and keeps the step
/// or takes it back.
/// </summary>
/// <remarks>
/// <para>
/// The step opens on the thread that runs handlers, and the runner captures the execution context right there, so the
/// step is ambient for every run of the batch whatever thread the batch resumes on and whether or not the dispatcher
/// carries the context of its caller.
/// </para>
/// <para>
/// Each run starts inside a visit of the dispatcher, so the runner of the command finds itself on the dispatcher thread
/// and starts the handler in that visit, inside the captured context.
/// </para>
/// </remarks>
/// <param name="catalog">The commands the requests name.</param>
/// <param name="options">The dispatcher and the undo step of the host.</param>
/// <param name="runAsync">Makes one run of the batch as the runner makes any run, with the events of a run.</param>
internal sealed class CommandBatchRunner(
	ICommandCatalog catalog,
	CommandRunnerOptions options,
	Func<CommandRunRequest, Task<CommandRunResult>> runAsync
)
{
	internal async Task<CommandBatchResult> RunAsync(CommandBatchRequest request, CancellationToken cancellationToken)
	{
		if (cancellationToken.IsCancellationRequested)
			return Refuse(CommandRunOutcome.Canceled, "The batch was canceled before it started, so no command ran.");

		// Without the group of a run the runner cannot tell an action that keeps no undo step, whose change a revert would miss.
		if (options.BeginBatchUndo is not { } beginBatchUndo || options.BeginUndoGroup is null)
		{
			return Refuse(
				CommandRunOutcome.Unavailable,
				"The application keeps no undo history that can take a batch back, so it runs no batch. Run the commands one at a time."
			);
		}

		IReadOnlyList<CommandRunRequest> runs = request.Runs;
		CommandDescriptor[] descriptors = new CommandDescriptor[runs.Count];

		// Every request is checked before any runs, so a fault in the last one costs no revert.
		for (int index = 0; index < runs.Count; index++)
		{
			CommandRunRequest run = runs[index];

			if (!catalog.TryGetDescriptor(run.CommandId, out CommandDescriptor? descriptor))
				return RefuseRun(CommandRunOutcome.NotFound, index, runs.Count, run.CommandId, $"No command has the id '{run.CommandId}'.");

			if (!descriptor.TryBindArguments(run.Arguments, out _, out string? invalid))
				return RefuseRun(CommandRunOutcome.InvalidArguments, index, runs.Count, run.CommandId, invalid);

			descriptors[index] = descriptor;
		}

		ICommandUndoHandle? step;
		ExecutionContext? context;

		try
		{
			string title = string.IsNullOrWhiteSpace(request.Title) ? DescribeStep(descriptors) : request.Title;

			(step, context) = await InvokeOnHandlerThreadAsync(context: null, () => OpenStep(beginBatchUndo, title)).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			return new CommandBatchResult(
				CommandRunOutcome.Failed,
				runs: [],
				failedRunIndex: null,
				revert: CommandBatchRevertOutcome.None,
				$"The undo step of the batch could not open, so no command ran: {exception.Message}",
				exception
			);
		}

		if (step is null)
		{
			return Refuse(
				CommandRunOutcome.Unavailable,
				"The undo step of the batch could not open here, such as inside another undo step, so no command ran."
			);
		}

		List<CommandRunResult> results = [];
		int? failedIndex = null;

		for (int index = 0; index < runs.Count; index++)
		{
			CommandRunResult result = await RunOneAsync(runs[index], context).ConfigureAwait(false);
			results.Add(result);

			if (result.Outcome != CommandRunOutcome.Completed)
			{
				failedIndex = index;
				break;
			}
		}

		if (failedIndex is null && !request.Preview)
			return await KeepAsync(step, context, results).ConfigureAwait(false);

		return await RevertAsync(step, context).ConfigureAwait(false) switch
		{
			null => DescribeReverted(runs, results, failedIndex),
			CommandUndoRefusedException refusal => DescribeRevertRefusal(runs, results, failedIndex, refusal),
			CommandUndoIncompleteException incomplete => DescribeIncompleteRevert(runs, results, failedIndex, incomplete),
			Exception fault => DescribeRevertFailure(runs, results, failedIndex, fault),
		};
	}

	// The step opens in a copy of the context of the handler thread, so an ambient step stays in the flow of the batch and never reaches the next
	// callback of a dispatcher that does not isolate its callbacks, such as an edit of the user that would join the batch and vanish with its revert.
	private static (ICommandUndoHandle? Step, ExecutionContext? Context) OpenStep(Func<string, ICommandUndoHandle?> beginBatchUndo, string title)
	{
		ExecutionContext outer =
			ExecutionContext.Capture()
			?? throw new InvalidOperationException("The thread that runs handlers suppressed the flow of its execution context, so the step of a batch cannot open apart from it.");

		return RunInContext(outer, () => (beginBatchUndo(title), ExecutionContext.Capture()));
	}

	// A step that cannot be read whole names its first action and counts the rest, as the Edit menu has one line for it. A query changes nothing the
	// step holds, so it names the step only in a batch of queries alone.
	private static string DescribeStep(CommandDescriptor[] descriptors)
	{
		CommandDescriptor[] actions = [.. descriptors.Where(descriptor => descriptor.Kind != CommandKind.Query)];
		string[] names = [.. (actions.Length > 0 ? actions : descriptors).Select(DescribeCommand).Distinct(StringComparer.Ordinal)];
		return names.Length == 1 ? names[0] : $"{names[0]} and {names.Length - 1} more";
	}

	// A command that asks for more input ends its title in an ellipsis, which names no part of what the step did.
	private static string DescribeCommand(CommandDescriptor descriptor)
	{
		string title = descriptor.Title ?? descriptor.Id;
		string trimmed = title.TrimEnd('.', '…', ' ');

		return trimmed.Length > 0 ? trimmed : title;
	}

	private static CommandBatchResult Refuse(CommandRunOutcome outcome, string message) =>
		new(outcome, runs: [], failedRunIndex: null, revert: CommandBatchRevertOutcome.None, message, exception: null);

	private static CommandBatchResult RefuseRun(CommandRunOutcome outcome, int index, int count, string commandId, string? reason) =>
		new(
			outcome,
			runs: [],
			failedRunIndex: index,
			revert: CommandBatchRevertOutcome.None,
			$"{DescribeRun(index, count, commandId)} cannot run, so no command ran: {reason}",
			exception: null
		);

	private static string DescribeRun(int index, int count, string commandId) => $"Command {index + 1} of {count}, '{commandId}',";

	private static CommandBatchResult DescribeReverted(IReadOnlyList<CommandRunRequest> runs, List<CommandRunResult> results, int? failedIndex)
	{
		if (failedIndex is not { } index)
		{
			return new CommandBatchResult(
				CommandRunOutcome.Completed,
				results,
				failedRunIndex: null,
				revert: CommandBatchRevertOutcome.Reverted,
				"The preview ran every command and took the changes back, so nothing changed.",
				exception: null
			);
		}

		CommandRunResult failed = results[index];
		string after = index == 0 ? "Nothing changed." : "The batch took back the commands before it, so nothing changed.";

		return new CommandBatchResult(
			failed.Outcome,
			results,
			index,
			revert: CommandBatchRevertOutcome.Reverted,
			$"{DescribeEnd(runs, failed, index)} {after}",
			failed.Exception
		);
	}

	// The step took nothing back and keeps what it holds as it keeps a kept batch, so the refusal is no fault of the batch and only the failing run
	// can carry an exception.
	private static CommandBatchResult DescribeRevertRefusal(
		IReadOnlyList<CommandRunRequest> runs,
		List<CommandRunResult> results,
		int? failedIndex,
		CommandUndoRefusedException refusal
	)
	{
		string staying = $"so the document still holds them, and the undo step keeps what it holds as it keeps a kept batch: {refusal.Message}";

		string message = failedIndex is { } index
			? $"{DescribeEnd(runs, results[index], index)} The batch took none of its changes back, {staying}"
			: $"The preview ran every command, but it took none of the changes back, {staying}";

		return new CommandBatchResult(
			CommandRunOutcome.Failed,
			results,
			failedIndex,
			revert: CommandBatchRevertOutcome.Refused,
			message,
			failedIndex is { } failed ? results[failed].Exception : null
		);
	}

	// The step took back what it still held, so the part it lost is no fault of the batch and only the failing run can carry an exception.
	private static CommandBatchResult DescribeIncompleteRevert(
		IReadOnlyList<CommandRunRequest> runs,
		List<CommandRunResult> results,
		int? failedIndex,
		CommandUndoIncompleteException incomplete
	)
	{
		string staying = $"so what it could not take back stays with no step to undo: {incomplete.Message}";

		string message = failedIndex is { } index
			? $"{DescribeEnd(runs, results[index], index)} The batch could not take back all of its changes, {staying}"
			: $"The preview ran every command, but it could not take back all of the changes, {staying}";

		return new CommandBatchResult(
			CommandRunOutcome.Failed,
			results,
			failedIndex,
			revert: CommandBatchRevertOutcome.Incomplete,
			message,
			failedIndex is { } failed ? results[failed].Exception : null
		);
	}

	private static CommandBatchResult DescribeRevertFailure(
		IReadOnlyList<CommandRunRequest> runs,
		List<CommandRunResult> results,
		int? failedIndex,
		Exception fault
	)
	{
		if (failedIndex is not { } index)
		{
			return new CommandBatchResult(
				CommandRunOutcome.Failed,
				results,
				failedRunIndex: null,
				revert: CommandBatchRevertOutcome.Failed,
				$"The preview ran every command, but taking the changes back failed, so they may remain: {fault.Message}",
				fault
			);
		}

		CommandRunResult failed = results[index];

		return new CommandBatchResult(
			CommandRunOutcome.Failed,
			results,
			index,
			revert: CommandBatchRevertOutcome.Failed,
			$"{DescribeEnd(runs, failed, index)} Taking back the commands before it failed, so their changes may remain: {fault.Message}",
			failed.Exception is { } earlier ? new AggregateException(earlier, fault) : fault
		);
	}

	private static string DescribeEnd(IReadOnlyList<CommandRunRequest> runs, CommandRunResult failed, int index) =>
		$"{DescribeRun(index, runs.Count, runs[index].CommandId)} ended as {failed.Outcome}: {failed.Message ?? "no reason was given."}";

	private async Task<CommandBatchResult> KeepAsync(ICommandUndoHandle step, ExecutionContext? context, List<CommandRunResult> results)
	{
		try
		{
			await InvokeOnHandlerThreadAsync(context, step.Dispose).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			return new CommandBatchResult(
				CommandRunOutcome.Failed,
				results,
				failedRunIndex: null,
				revert: CommandBatchRevertOutcome.None,
				$"Every command ran, but the undo step of the batch could not close, so it cannot be trusted: {exception.Message}",
				exception
			);
		}

		return new CommandBatchResult(
			CommandRunOutcome.Completed,
			results,
			failedRunIndex: null,
			revert: CommandBatchRevertOutcome.None,
			message: null,
			exception: null
		);
	}

	// The step is disposed whatever the revert did, and a disposal after a revert keeps nothing, as ICommandUndoHandle states.
	private async Task<Exception?> RevertAsync(ICommandUndoHandle step, ExecutionContext? context)
	{
		Exception? fault = null;

		try
		{
			Task revert = await InvokeOnHandlerThreadAsync(context, () => step.RevertAsync(CancellationToken.None).AsTask()).ConfigureAwait(false);
			await revert.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			fault = exception;
		}

		try
		{
			await InvokeOnHandlerThreadAsync(context, step.Dispose).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			fault = fault is null ? exception : new AggregateException(fault, exception);
		}

		return fault;
	}

	// A dispatcher that refuses the visit starts no handler, as for a run of its own.
	private async Task<CommandRunResult> RunOneAsync(CommandRunRequest run, ExecutionContext? context)
	{
		try
		{
			Task<CommandRunResult> started = await InvokeOnHandlerThreadAsync(context, () => runAsync(run)).ConfigureAwait(false);
			return await started.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			return new CommandRunResult(
				CommandRunOutcome.Unavailable,
				message: $"The dispatcher refused the work, so the command did not start: {exception.Message}"
			);
		}
	}

	private Task InvokeOnHandlerThreadAsync(ExecutionContext? context, Action callback)
	{
		void Run()
		{
			if (context is null)
				callback();
			else
				ExecutionContext.Run(context, _ => callback(), state: null);
		}

		if (options.Dispatcher is { } dispatcher)
			return dispatcher.InvokeAsync(Run);

		try
		{
			Run();
			return Task.CompletedTask;
		}
		catch (Exception exception)
		{
			return Task.FromException(exception);
		}
	}

	private Task<TResult> InvokeOnHandlerThreadAsync<TResult>(ExecutionContext? context, Func<TResult> callback)
	{
		TResult Run() => context is null ? callback() : RunInContext(context, callback);

		if (options.Dispatcher is { } dispatcher)
			return dispatcher.InvokeAsync(Run);

		try
		{
			return Task.FromResult(Run());
		}
		catch (Exception exception)
		{
			return Task.FromException<TResult>(exception);
		}
	}

	// The value reaches the caller through a one-element array, because the callback of ExecutionContext.Run returns nothing.
	private static TResult RunInContext<TResult>(ExecutionContext context, Func<TResult> callback)
	{
		TResult[] result = new TResult[1];

		ExecutionContext.Run(context, _ => result[0] = callback(), state: null);

		return result[0];
	}
}
