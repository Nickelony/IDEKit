using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>The state of one run between the start of its handler and the close of its undo step.</summary>
/// <remarks>
/// <see cref="Start"/> runs on the dispatcher thread when there is one, and <see cref="FinishAsync"/> closes the run on that thread again, so a
/// thread-affine undo step ends where it began. A handler that completes inside <see cref="Start"/> needs no second visit.
/// </remarks>
internal sealed class CommandRunState(CommandDescriptor descriptor, object? arguments, CommandRunnerOptions options, CancellationToken cancellationToken)
{
	private readonly CommandContext _context = new();

	private IDisposable? _scope;
	private Task<object?>? _handler;
	private CommandRunResult? _result;
	private bool _hasStarted;

	/// <summary>Whether the dispatcher ran <see cref="Start"/>, so a failure of the dispatcher after that point does not mean the run never began.</summary>
	internal bool HasStarted => Volatile.Read(ref _hasStarted);

	internal void Start()
	{
		Volatile.Write(ref _hasStarted, true);

		if (cancellationToken.IsCancellationRequested)
		{
			_result = Canceled();
			return;
		}

		try
		{
			if (descriptor.Kind != CommandKind.Query && options.UndoScopeFactory is { } factory)
				_scope = factory(descriptor);
		}
		catch (Exception exception)
		{
			_result = Failed($"The undo step could not start: {exception.Message}", exception);
			return;
		}

		_handler = descriptor.InvokeAsync(arguments, _context, cancellationToken);

		if (_handler.IsCompleted)
			_result = Complete();
	}

	internal async Task<CommandRunResult> FinishAsync()
	{
		if (_result is not null)
			return _result;

		if (_handler is null)
			return Failed("The run did not start.", exception: null);

		// Complete reads the outcome of the handler, so waiting for it here must not throw. The option is not valid for Task<T>.
		Task handler = _handler;

		await handler.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (options.Dispatcher is not { } dispatcher)
			return Complete();

		try
		{
			await dispatcher.InvokeAsync(() => _result ??= Complete()).ConfigureAwait(false);
		}
		catch (Exception)
		{
			// A dispatcher that shuts down after the start refuses the closing visit. The step is closed where the handler ended, because
			// leaving it open would hold the undo history of the host.
		}

		return _result ??= Complete();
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
			result = new CommandRunResult(CommandRunOutcome.Unavailable, Message: exception.Message);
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

	private static CommandRunResult Canceled() => new(CommandRunOutcome.Canceled, Message: "The run was canceled.");

	private static CommandRunResult Failed(string message, Exception? exception) => new(CommandRunOutcome.Failed, Message: message, Exception: exception);
}
