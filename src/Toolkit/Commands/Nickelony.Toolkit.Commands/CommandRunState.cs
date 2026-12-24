using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>The state of one run between the start of its handler and the close of its undo step.</summary>
/// <remarks>
/// <see cref="Start"/> runs on the dispatcher
/// thread when there is one, and <see cref="FinishAsync"/> closes the run on that thread again, so a thread-affine undo
/// step ends where it began. A handler that completes inside <see cref="Start"/> needs no second visit. The run hands
/// its result to <c>onFinished</c> once, in the same visit that closes the undo step, so the subscribers of the runner
/// hear it on that thread too. A request without arguments asks the availability check of the descriptor in that visit,
/// before the undo step opens. A run of a batch whose command opts out of the undo step ends as unavailable before its
/// handler starts.
/// </remarks>
internal sealed class CommandRunState(
	CommandDescriptor descriptor,
	object? arguments,
	bool sendsArguments,
	bool isInBatch,
	CommandRunnerOptions options,
	IProgress<CommandProgress>? progress,
	Action<CommandRunResult> onFinished,
	CancellationToken cancellationToken
)
{
	private readonly CommandContext _context = new(progress);

	private IDisposable? _scope;
	private Task<object?>? _handler;
	private bool _hasStarted;

	/// <summary>
	/// Whether the dispatcher ran <see cref="Start"/>, so a failure of the dispatcher after that point does not mean
	/// the run never began.
	/// </summary>
	internal bool HasStarted => Volatile.Read(ref _hasStarted);

	/// <summary>The result, or <see langword="null"/> while the run is still going.</summary>
	internal CommandRunResult? Result { get; private set; }

	internal void Start()
	{
		Volatile.Write(ref _hasStarted, true);

		if (cancellationToken.IsCancellationRequested)
		{
			Publish(Canceled());
			return;
		}

		if (!sendsArguments && FindUnavailableResult() is { } unavailable)
		{
			Publish(unavailable);
			return;
		}

		bool optsOut;

		try
		{
			if (descriptor.Kind != CommandKind.Query && options.BeginUndoGroup is { } beginUndoGroup)
			{
				_scope = beginUndoGroup(descriptor);
				optsOut = _scope is null;
			}
			else
			{
				optsOut = false;
			}
		}
		catch (Exception exception)
		{
			Publish(Failed($"The undo step could not start: {exception.Message}", exception));
			return;
		}

		// A command that opts out of the undo step, such as an undo itself, changes what the step of the batch does not hold, so a revert would
		// miss it.
		if (isInBatch && optsOut)
		{
			Publish(
				new CommandRunResult(
					CommandRunOutcome.Unavailable,
					message: $"'{descriptor.Title ?? descriptor.Id}' keeps no undo step, so a batch cannot take it back. Run it on its own."
				)
			);

			return;
		}

		_handler = descriptor.InvokeAsync(arguments, _context, cancellationToken);

		if (_handler.IsCompleted)
			Publish(Complete());
	}

	internal async Task<CommandRunResult> FinishAsync()
	{
		if (Result is not null)
			return Result;

		if (_handler is null)
			return Publish(Failed("The run did not start.", exception: null));

		// Complete reads the outcome of the handler, so waiting for it here must not throw. The option is not valid for Task<T>.
		Task handler = _handler;

		await handler.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (options.Dispatcher is not { } dispatcher)
			return Publish(Complete());

		try
		{
			await dispatcher.InvokeAsync(PublishOnce).ConfigureAwait(false);
		}
		catch (Exception)
		{
			// A dispatcher that shuts down after the start refuses the closing visit. The step is closed where the handler ended, because
			// leaving it open would hold the undo history of the host.
		}

		PublishOnce();

		return Result!;
	}

	// The checks belong to the host, so an unsupported command or a reason ends the run as Unavailable and an exception of a check as Failed.
	// None of them opens an undo step.
	private CommandRunResult? FindUnavailableResult()
	{
		try
		{
			if (!descriptor.IsSupported())
				return new CommandRunResult(CommandRunOutcome.Unavailable, message: descriptor.DescribeUnsupported());
		}
		catch (Exception exception)
		{
			return Failed($"The support check of the command failed: {exception.Message}", exception);
		}

		if (descriptor.AnswersWhenUnavailable)
			return null;

		try
		{
			return descriptor.GetUnavailableReason() is { } reason ? new CommandRunResult(CommandRunOutcome.Unavailable, message: reason) : null;
		}
		catch (Exception exception)
		{
			return Failed($"The availability check of the command failed: {exception.Message}", exception);
		}
	}

	private void PublishOnce()
	{
		if (Result is null)
			Publish(Complete());
	}

	private CommandRunResult Publish(CommandRunResult result)
	{
		Result = result;
		onFinished(result);

		return result;
	}

	// The handler is complete here, so reading it does not block.
	private CommandRunResult Complete()
	{
		CommandRunResult result;

		try
		{
			object? answer = _handler!.GetAwaiter().GetResult();
			result = new CommandRunResult(CommandRunOutcome.Completed, descriptor.ToResultElement(answer)) { Attachments = _context.Attachments };
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			result = Canceled();
		}
		catch (CommandUnavailableException exception)
		{
			result = new CommandRunResult(CommandRunOutcome.Unavailable, message: exception.Message, exception: exception.InnerException);
		}
		catch (CommandInvalidArgumentsException exception)
		{
			result = new CommandRunResult(CommandRunOutcome.InvalidArguments, message: exception.Message, exception: exception.InnerException);
		}
		catch (Exception exception)
		{
			result = Failed(exception.Message, exception);
		}

		return CloseScope(result);
	}

	private CommandRunResult CloseScope(CommandRunResult result)
	{
		IDisposable? scope = Interlocked.Exchange(ref _scope, null);

		if (scope is null)
			return result;

		try
		{
			scope.Dispose();
		}
		catch (Exception exception)
		{
			// The step that cannot be trusted is the graver fault, and the earlier failure of the run stays in the evidence.
			return result.Exception is { } earlier
				? Failed($"{earlier.Message} Then the undo step could not close: {exception.Message}", new AggregateException(earlier, exception))
				: Failed($"The undo step could not close: {exception.Message}", exception);
		}

		return result;
	}

	private static CommandRunResult Canceled() => new(CommandRunOutcome.Canceled, message: "The run was canceled.");

	private static CommandRunResult Failed(string message, Exception? exception) =>
		new(CommandRunOutcome.Failed, message: message, exception: exception);
}
