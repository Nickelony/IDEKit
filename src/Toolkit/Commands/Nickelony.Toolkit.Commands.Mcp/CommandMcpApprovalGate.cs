using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>How an approval question ended.</summary>
internal enum CommandMcpApprovalOutcome
{
	/// <summary>The host allowed the command for the session, and the allowance holds for the rest of it.</summary>
	Allowed,

	/// <summary>
	/// The host allowed the calls that waited for the question with the arguments it showed, and the next call
	/// for the command asks again.
	/// </summary>
	AllowedOnce,

	/// <summary>The host refused the command.</summary>
	Denied,

	/// <summary>The host did not answer within the bound.</summary>
	TimedOut,

	/// <summary>The host refused the command a moment ago, so it was not asked again.</summary>
	CoolingDown,

	/// <summary>The callback of the host threw.</summary>
	Failed,

	/// <summary>
	/// The session ended, or every call that waited for the answer was canceled, before the host answered.
	/// </summary>
	Canceled,
}

/// <summary>
/// Asks the host to approve the commands of one session, remembers what it allowed, and shares one question
/// between concurrent calls.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Only an allowance for the session is remembered for good. A timeout, a fault and a cancellation leave no entry,
/// so the next call for the command asks again, and a refusal holds the question back only for the cooldown
/// of the options.
/// </description>
/// </item>
/// <item>
/// <description>
/// A question runs on its own token, which the session and the loss of the last waiting call cancel, so one call
/// that gives up does not cancel the question another call still waits for.
/// </description>
/// </item>
/// <item>
/// <description>
/// The wait is bounded by <see cref="Task.WaitAsync(TimeSpan, CancellationToken)"/> and not by the token alone,
/// because a callback that ignores its token must not hold a call for good.
/// </description>
/// </item>
/// <item>
/// <description>
/// The callback runs on the dispatcher thread of the runner when the runner has one, because it shows a dialog.
/// It never runs twice at once: the sessions of a server share one turn, so the user sees one question at a time.
/// The turn stays with a callback that the wait gave up on until that callback returns, so a dialog that ignored
/// its token is not joined by a second one.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class CommandMcpApprovalGate
{
	private readonly Func<CommandMcpApprovalRequest, CancellationToken, Task<CommandMcpApprovalDecision>> _approveAsync;
	private readonly TimeSpan _noticeInterval;

	private readonly CancellationToken _cancellationToken;
	private readonly SemaphoreSlim _turn;
	private readonly TimeProvider _time;
	private readonly Dictionary<string, long> _refusedAt = new(StringComparer.Ordinal);
	private readonly Func<Action, Task> _invokeOnHandlerThread;
	private readonly ILogger _logger;
	private readonly object _sync = new();
	private readonly Dictionary<string, QuestionState> _asks = new(StringComparer.Ordinal);

	/// <param name="options">The options of the server, which carry the callback and the bound.</param>
	/// <param name="logger">The logger that records a fault of the callback.</param>
	/// <param name="turn">
	/// The turn that every session of the server shares, so that one question is asked at a time.
	/// </param>
	/// <param name="cancellationToken">A token that cancels every question when the session ends.</param>
	/// <param name="invokeOnHandlerThread">
	/// Runs an action on the thread of the handlers of the runner and completes after it ran,
	/// or <see langword="null"/> to call the callback on a bridge thread.
	/// </param>
	/// <param name="noticeInterval">
	/// How often a call that waits repeats its notice,
	/// or <see langword="null"/> for <see cref="DefaultNoticeInterval"/>.
	/// </param>
	/// <param name="timeProvider">
	/// The clock of the refusal cooldown, or <see langword="null"/> for the system clock.
	/// </param>
	internal CommandMcpApprovalGate(
		CommandMcpServerOptions options,
		ILogger logger,
		SemaphoreSlim turn,
		CancellationToken cancellationToken,
		Func<Action, Task>? invokeOnHandlerThread = null,
		TimeSpan? noticeInterval = null,
		TimeProvider? timeProvider = null
	)
	{
		IsEnabled = options.ApproveAsync is not null;

		_approveAsync = options.ApproveAsync ?? ((_, _) => Task.FromResult(CommandMcpApprovalDecision.AllowForSession));
		Timeout = options.ApprovalTimeout;

		_cancellationToken = cancellationToken;
		_turn = turn;
		_invokeOnHandlerThread = invokeOnHandlerThread ?? (static action => Task.Run(action));
		_logger = logger;
		_noticeInterval = noticeInterval ?? DefaultNoticeInterval;

		RefusalCooldown = options.RefusalCooldown;
		_time = timeProvider ?? TimeProvider.System;
	}

	/// <summary>
	/// How often a call that waits for the user repeats its progress notice, so a client that gives up on silence
	/// keeps waiting.
	/// </summary>
	internal static TimeSpan DefaultNoticeInterval { get; } = TimeSpan.FromSeconds(10);

	/// <summary>Whether the host asks to approve runs.</summary>
	internal bool IsEnabled { get; }

	/// <summary>The bound on the wait for the host.</summary>
	internal TimeSpan Timeout { get; }

	/// <summary>How long a refusal holds the question for the same command back.</summary>
	internal TimeSpan RefusalCooldown { get; }

	/// <summary>How much of the cooldown after a refusal of a command is left.</summary>
	/// <param name="commandId">The id of the command.</param>
	/// <returns>
	/// The time left, or <see cref="TimeSpan.Zero"/> when the command was not refused or the cooldown is over.
	/// </returns>
	internal TimeSpan GetCooldownRemaining(string commandId)
	{
		lock (_sync)
		{
			if (!_refusedAt.TryGetValue(commandId, out long refusedAt))
				return TimeSpan.Zero;

			TimeSpan left = RefusalCooldown - _time.GetElapsedTime(refusedAt);

			if (left > TimeSpan.Zero)
				return left;

			_refusedAt.Remove(commandId);

			return TimeSpan.Zero;
		}
	}

	/// <summary>Waits until the host has approved the command in this session, or has not.</summary>
	/// <param name="command">The command the agent asked to run.</param>
	/// <param name="arguments">The arguments of the call, or <see langword="null"/> when it sent none.</param>
	/// <param name="clientName">The name the client gave itself.</param>
	/// <param name="progress">
	/// Receives a notice at once, and again at each interval, while this call waits for an answer,
	/// or <see langword="null"/> when the client asked for no progress. A command that is already allowed gets
	/// no notice.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that ends the wait of this call, and the question when no other call waits for it.
	/// </param>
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
		string argumentsKey = GetArgumentsKey(arguments);

		while (true)
		{
			(CommandMcpApprovalOutcome outcome, string askedArgumentsKey) = await JoinQuestionAsync(
					command,
					arguments,
					clientName,
					progress,
					cancellationToken
				)
				.ConfigureAwait(false);

			// An allow-once answer covers what the user saw. A call that joined the question with other arguments asks for itself.
			if (outcome != CommandMcpApprovalOutcome.AllowedOnce || string.Equals(askedArgumentsKey, argumentsKey, StringComparison.Ordinal))
				return outcome;
		}
	}

	/// <summary>
	/// The text that tells the arguments of two calls apart, which is empty for a call that sent none.
	/// </summary>
	/// <param name="arguments">The arguments of the call, or <see langword="null"/> when it sent none.</param>
	/// <returns>The JSON text of the arguments.</returns>
	internal static string GetArgumentsKey(JsonElement? arguments) => arguments?.GetRawText() ?? string.Empty;

	private async Task<(CommandMcpApprovalOutcome Outcome, string ArgumentsKey)> JoinQuestionAsync(
		CommandDescriptor command,
		JsonElement? arguments,
		string clientName,
		IProgress<CommandProgress>? progress,
		CancellationToken cancellationToken
	)
	{
		if (GetCooldownRemaining(command.Id) > TimeSpan.Zero)
			return (CommandMcpApprovalOutcome.CoolingDown, string.Empty);

		QuestionState ask;
		bool isNew = false;

		lock (_sync)
		{
			if (!_asks.TryGetValue(command.Id, out QuestionState? existing))
			{
				existing = new QuestionState(CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken), GetArgumentsKey(arguments));
				_asks[command.Id] = existing;
				isNew = true;
			}

			ask = existing;
			ask.Waiters++;
		}

		if (isNew)
		{
			_ = RunAskAsync(
				ask,

				new CommandMcpApprovalRequest
				{
					Command = command,
					Arguments = arguments?.Clone(),
					ClientName = clientName,
				}
			);
		}

		using var stopNotices = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		Task notices =
			progress is not null && !ask.Answer.Task.IsCompleted
				? CommandMcpProgressSender.RepeatAsync(
					progress,
					message: WaitingNotice(command.Id),
					interval: _noticeInterval,
					cancellationToken: stopNotices.Token
				)
				: Task.CompletedTask;

		try
		{
			return (await ask.Answer.Task.WaitAsync(cancellationToken).ConfigureAwait(false), ask.ArgumentsKey);
		}
		finally
		{
			await stopNotices.CancelAsync().ConfigureAwait(false);
			await notices.ConfigureAwait(false);

			Leave(command.Id, ask);
		}
	}

	// A client that sent a progress token waits for a sign of life, and the user may take the whole bound to answer.
	private string WaitingNotice(string commandId) =>
		$"Waiting for the person at the application to approve the command '{commandId}', for up to {CommandMcpToolSet.Duration(Timeout)}.";

	private async Task RunAskAsync(QuestionState ask, CommandMcpApprovalRequest request)
	{
		CommandMcpApprovalOutcome outcome;

		try
		{
			// A question waits for the one before it for at most the bound, and then has the whole bound for its own answer.
			if (!await _turn.WaitAsync(Timeout, ask.Cancellation.Token).ConfigureAwait(false))
				throw new TimeoutException();

			Task<CommandMcpApprovalDecision> callback = CallAsync(request, ask.Cancellation.Token);

			// The turn goes back when the callback returns and not when the wait gives up on it, so a dialog that ignored its token stays alone.
			_ = callback.ContinueWith(
				continuationAction: task =>
				{
					_ = task.Exception;
					_turn.Release();
				},

				cancellationToken: CancellationToken.None,
				continuationOptions: TaskContinuationOptions.ExecuteSynchronously,
				scheduler: TaskScheduler.Default
			);

			CommandMcpApprovalDecision decision = await callback.WaitAsync(Timeout, ask.Cancellation.Token).ConfigureAwait(false);
			outcome = ToOutcome(decision, request.Command.Id);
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

		// The entry goes before the answer is published, so a call that reads a refusal and tries again finds no entry. After a refusal it finds the
		// cooldown instead, which is recorded first for the same reason.
		if (outcome == CommandMcpApprovalOutcome.Denied && RefusalCooldown > TimeSpan.Zero)
		{
			lock (_sync)
				_refusedAt[request.Command.Id] = _time.GetTimestamp();
		}

		// Only an allowance for the session keeps its entry, so every other answer, allow once included, lets the next call ask again.
		if (outcome != CommandMcpApprovalOutcome.Allowed)
			Remove(request.Command.Id, ask);

		ask.Answer.TrySetResult(outcome);
		ask.Cancellation.Dispose();
	}

	private CommandMcpApprovalOutcome ToOutcome(CommandMcpApprovalDecision decision, string commandId)
	{
		switch (decision)
		{
			case CommandMcpApprovalDecision.Refuse:
				return CommandMcpApprovalOutcome.Denied;

			case CommandMcpApprovalDecision.AllowOnce:
				return CommandMcpApprovalOutcome.AllowedOnce;

			case CommandMcpApprovalDecision.AllowForSession:
				return CommandMcpApprovalOutcome.Allowed;

			default:
				_logger.LogError(
					"The approval callback of the agent bridge returned the undefined decision {Decision} for the command '{CommandId}'.",
					(int)decision,
					commandId
				);

				return CommandMcpApprovalOutcome.Failed;
		}
	}

	// The host shows a dialog, so the callback starts on the thread of the runner's dispatcher, as the handlers of the runner do.
	private async Task<CommandMcpApprovalDecision> CallAsync(CommandMcpApprovalRequest request, CancellationToken cancellationToken)
	{
		var started = new TaskCompletionSource<Task<CommandMcpApprovalDecision>>(TaskCreationOptions.RunContinuationsAsynchronously);

		await _invokeOnHandlerThread(() => started.SetResult(_approveAsync(request, cancellationToken))).ConfigureAwait(false);

		return await (await started.Task.ConfigureAwait(false)).ConfigureAwait(false);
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

	private sealed class QuestionState(CancellationTokenSource cancellation, string argumentsKey)
	{
		// The arguments of the call that raised the question, which the user saw.
		internal string ArgumentsKey { get; } = argumentsKey;

		internal CancellationTokenSource Cancellation { get; } = cancellation;

		internal TaskCompletionSource<CommandMcpApprovalOutcome> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal int Waiters { get; set; }
	}
}
