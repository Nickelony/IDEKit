using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>How an approval question ended.</summary>
internal enum CommandMcpApprovalOutcome
{
	/// <summary>The host allowed the command, and the allowance holds for the rest of the session.</summary>
	Allowed,

	/// <summary>The host refused the command.</summary>
	Denied,

	/// <summary>The host did not answer within the bound.</summary>
	TimedOut,

	/// <summary>The callback of the host threw.</summary>
	Failed,

	/// <summary>The session ended, or every call that waited for the answer was canceled, before the host answered.</summary>
	Canceled,
}

/// <summary>
/// Asks the host to approve the commands of one session, remembers what it allowed, and shares one question between concurrent calls.
/// </summary>
/// <remarks>
/// <para>
/// Only an allowance is remembered. A refusal, a timeout, a fault and a cancellation leave no entry, so the next
/// call for the command asks again. A question runs on its own token, which the session and the loss of the last waiting call cancel, so one call
/// that gives up does not cancel the question another call still waits for.
/// </para>
/// <para>
/// The wait is bounded by <see cref="Task.WaitAsync(TimeSpan, CancellationToken)"/> and not by the token alone, because a callback that ignores
/// its token must not hold a call for good.
/// </para>
/// </remarks>
internal sealed class CommandMcpApprovalGate
{
	private readonly Func<CommandMcpApprovalRequest, CancellationToken, Task<bool>> _approveAsync;

	private readonly TimeSpan _timeout;
	private readonly TimeSpan _noticeInterval;

	private readonly CancellationToken _cancellationToken;
	private readonly ILogger _logger;
	private readonly object _sync = new();
	private readonly Dictionary<string, QuestionState> _asks = new(StringComparer.Ordinal);

	/// <param name="options">The options of the server, which carry the callback and the bound.</param>
	/// <param name="logger">The logger that records a fault of the callback.</param>
	/// <param name="cancellationToken">A token that cancels every question when the session ends.</param>
	/// <param name="noticeInterval">
	/// How often a call that waits repeats its notice, or <see langword="null"/> for <see cref="DefaultNoticeInterval"/>.
	/// </param>
	internal CommandMcpApprovalGate(
		CommandMcpServerOptions options,
		ILogger logger,
		CancellationToken cancellationToken,
		TimeSpan? noticeInterval = null
	)
	{
		IsEnabled = options.ApproveAsync is not null;

		_approveAsync = options.ApproveAsync ?? ((_, _) => Task.FromResult(true));
		_timeout = options.ApprovalTimeout;
		_cancellationToken = cancellationToken;
		_logger = logger;
		_noticeInterval = noticeInterval ?? DefaultNoticeInterval;
	}

	/// <summary>How often a call that waits for the person repeats its progress notice, so a client that gives up on silence keeps waiting.</summary>
	internal static TimeSpan DefaultNoticeInterval { get; } = TimeSpan.FromSeconds(10);

	/// <summary>Indicates whether the host asked to approve runs.</summary>
	internal bool IsEnabled { get; }

	/// <summary>The bound on the wait for the host.</summary>
	internal TimeSpan Timeout => _timeout;

	/// <summary>Waits until the host has approved the command in this session, or has not.</summary>
	/// <param name="command">The command the agent asked to run.</param>
	/// <param name="arguments">The arguments of the call, or <see langword="null"/> when it sent none.</param>
	/// <param name="clientName">The name the client gave itself.</param>
	/// <param name="progress">
	/// Receives a notice at once, and again at each interval, while this call waits for an answer, or <see langword="null"/> when the client asked
	/// for no progress. A command that is already allowed gets no notice.
	/// </param>
	/// <param name="cancellationToken">A token that ends the wait of this call, and the question when no other call waits for it.</param>
	/// <returns>How the question ended.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	internal async Task<CommandMcpApprovalOutcome> RequestAsync(
		CommandDescriptor command,
		JsonElement? arguments,
		string clientName,
		IProgress<CommandProgress>? progress,
		CancellationToken cancellationToken
	)
	{
		QuestionState ask;
		bool isNew = false;

		lock (_sync)
		{
			if (!_asks.TryGetValue(command.Id, out QuestionState? existing))
			{
				existing = new QuestionState(CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken));
				_asks[command.Id] = existing;
				isNew = true;
			}

			ask = existing;
			ask.Waiters++;
		}

		if (isNew)
			_ = RunAskAsync(ask, new CommandMcpApprovalRequest(command, arguments?.Clone(), clientName));

		using var stopNotices = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		Task notices = progress is not null && !ask.Answer.Task.IsCompleted
			? NoticeAsync(progress, command.Id, stopNotices.Token)
			: Task.CompletedTask;

		try
		{
			return await ask.Answer.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await stopNotices.CancelAsync().ConfigureAwait(false);
			await notices.ConfigureAwait(false);

			Leave(command.Id, ask);
		}
	}

	// A client that sent a progress token waits for a sign of life, and the person may take the whole bound to answer.
	private async Task NoticeAsync(IProgress<CommandProgress> progress, string commandId, CancellationToken cancellationToken)
	{
		string message =
			$"Waiting for the person at the application to approve the command '{commandId}', for up to {CommandMcpToolSet.Duration(_timeout)}.";

		try
		{
			while (!cancellationToken.IsCancellationRequested)
			{
				progress.Report(new CommandProgress(null, message));
				await Task.Delay(_noticeInterval, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException)
		{
			// The answer arrived, or the call was canceled, which is how the notices end.
		}
	}

	private async Task RunAskAsync(QuestionState ask, CommandMcpApprovalRequest request)
	{
		CommandMcpApprovalOutcome outcome;

		try
		{
			bool isAllowed = await _approveAsync(request, ask.Cancellation.Token).WaitAsync(_timeout, ask.Cancellation.Token).ConfigureAwait(false);
			outcome = isAllowed ? CommandMcpApprovalOutcome.Allowed : CommandMcpApprovalOutcome.Denied;
		}
		catch (TimeoutException)
		{
			outcome = CommandMcpApprovalOutcome.TimedOut;
			Cancel(ask);
		}
		catch (OperationCanceledException) when (ask.Cancellation.IsCancellationRequested)
		{
			outcome = CommandMcpApprovalOutcome.Canceled;
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "The approval callback of the agent bridge failed for the command '{CommandId}'.", request.Command.Id);
			outcome = CommandMcpApprovalOutcome.Failed;
		}

		// The entry goes before the answer is published, so a call that reads a refusal and tries again finds no entry and asks again.
		if (outcome != CommandMcpApprovalOutcome.Allowed)
			Remove(request.Command.Id, ask);

		ask.Answer.TrySetResult(outcome);
		ask.Cancellation.Dispose();
	}

	private void Leave(string commandId, QuestionState ask)
	{
		bool isAbandoned;

		lock (_sync)
		{
			ask.Waiters--;
			isAbandoned = ask.Waiters == 0 && !ask.Answer.Task.IsCompleted;

			if (isAbandoned && _asks.TryGetValue(commandId, out QuestionState? current) && ReferenceEquals(current, ask))
				_asks.Remove(commandId);
		}

		if (isAbandoned)
			Cancel(ask);
	}

	private void Remove(string commandId, QuestionState ask)
	{
		lock (_sync)
		{
			if (_asks.TryGetValue(commandId, out QuestionState? current) && ReferenceEquals(current, ask))
				_asks.Remove(commandId);
		}
	}

	private static void Cancel(QuestionState ask)
	{
		try
		{
			ask.Cancellation.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// The question ended first, and nothing is left to cancel.
		}
	}

	private sealed class QuestionState(CancellationTokenSource cancellation)
	{
		internal CancellationTokenSource Cancellation { get; } = cancellation;

		internal TaskCompletionSource<CommandMcpApprovalOutcome> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal int Waiters { get; set; }
	}
}
