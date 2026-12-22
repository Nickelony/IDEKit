namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>The approval callback of a test: it records each question and answers as the test says.</summary>
internal sealed class RecordingApprovalCallback
{
	private readonly List<Ask> _asks = [];
	private readonly Queue<TaskCompletionSource<CommandMcpApprovalDecision>> _pending = new();

	private readonly TaskCompletionSource<CommandMcpApprovalDecision> _held = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private int _running;
	private int _maxRunning;

	/// <summary>
	/// Whether the callback allows the command for the session; <see cref="DecideWith"/> takes precedence.
	/// </summary>
	public Func<Ask, bool> Decide { get; set; } = _ => true;

	/// <summary>
	/// The decision the callback returns, in place of the one <see cref="Decide"/> states, or <see langword="null"/>.
	/// </summary>
	public Func<Ask, CommandMcpApprovalDecision>? DecideWith { get; set; }

	/// <summary>Holds each question until <see cref="Answer"/>.</summary>
	public bool Hold { get; set; }

	/// <summary>
	/// Holds each question until <see cref="AnswerNext"/> answers it, in the order the questions arrived.
	/// </summary>
	public bool HoldEach { get; set; }

	/// <summary>Never answers and ignores the token, as a callback that lost its dialog does.</summary>
	public bool NeverAnswers { get; set; }

	/// <summary>
	/// Makes a held question ignore the token, as a dialog that stays open after the bridge gave up on it.
	/// </summary>
	public bool IgnoresToken { get; set; }

	/// <summary>The most callbacks that were running at one time.</summary>
	public int MaxRunning => Volatile.Read(ref _maxRunning);

	public IReadOnlyList<Ask> Asks
	{
		get
		{
			lock (_asks)
				return [.. _asks];
		}
	}

	/// <summary>
	/// The options of a server that asks this callback; the refusal cooldown is off unless a test asks for it.
	/// </summary>
	public CommandMcpServerOptions Options(TimeSpan? timeout = null, TimeSpan? refusalCooldown = null)
	{
		return new CommandMcpServerOptions
		{
			ApproveAsync = AskAsync,
			ApprovalTimeout = timeout ?? TimeSpan.FromSeconds(30),
			RefusalCooldown = refusalCooldown ?? TimeSpan.Zero,
		};
	}

	public Ask Single()
	{
		Assert.HasCount(1, Asks);
		return Asks[0];
	}

	public void Answer(bool allow) => Answer(ToDecision(allow));

	public void Answer(CommandMcpApprovalDecision decision) => _held.SetResult(decision);

	/// <summary>Answers the question that has waited longest.</summary>
	public void AnswerNext(bool allow) => AnswerNext(ToDecision(allow));

	public void AnswerNext(CommandMcpApprovalDecision decision)
	{
		TaskCompletionSource<CommandMcpApprovalDecision> next;

		lock (_pending)
			next = _pending.Dequeue();

		next.SetResult(decision);
	}

	private static CommandMcpApprovalDecision ToDecision(bool allow) =>
		allow ? CommandMcpApprovalDecision.AllowForSession : CommandMcpApprovalDecision.Deny;

	private async Task<CommandMcpApprovalDecision> AskAsync(CommandMcpApprovalRequest request, CancellationToken cancellationToken)
	{
		var ask = new Ask(
			CommandId: request.Command.Id,
			Arguments: request.Arguments,
			ClientName: request.ClientName,
			ThreadId: Environment.CurrentManagedThreadId,
			IsThreadPoolThread: Thread.CurrentThread.IsThreadPoolThread,
			Token: cancellationToken,
			Batch: request.Batch
		);

		int running = Interlocked.Increment(ref _running);

		int seen;

		do seen = Volatile.Read(ref _maxRunning);
		while (running > seen && Interlocked.CompareExchange(ref _maxRunning, running, seen) != seen);

		try
		{
			lock (_asks)
				_asks.Add(ask);

			if (NeverAnswers)
				await new TaskCompletionSource().Task;

			if (HoldEach)
			{
				var own = new TaskCompletionSource<CommandMcpApprovalDecision>(TaskCreationOptions.RunContinuationsAsynchronously);

				lock (_pending)
					_pending.Enqueue(own);

				return IgnoresToken ? await own.Task : await own.Task.WaitAsync(cancellationToken);
			}

			if (Hold)
				return await _held.Task.WaitAsync(cancellationToken);

			return DecideWith?.Invoke(ask) ?? ToDecision(Decide(ask));
		}
		finally
		{
			Interlocked.Decrement(ref _running);
		}
	}

	public sealed record Ask(
		string CommandId,
		System.Text.Json.JsonElement? Arguments,
		string ClientName,
		int ThreadId,
		bool IsThreadPoolThread,
		CancellationToken Token,
		CommandBatchRequest? Batch = null
	);
}
