namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>The approval callback of a test: it records each question and answers as the test says.</summary>
internal sealed class RecordingApprovalCallback
{
	private readonly List<Ask> _asks = [];
	private TaskCompletionSource<bool> _held = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public Func<Ask, bool> Decide { get; set; } = _ => true;

	/// <summary>Holds each question until <see cref="Answer"/>.</summary>
	public bool Hold { get; set; }

	/// <summary>Never answers and ignores the token, as a callback that lost its dialog does.</summary>
	public bool NeverAnswers { get; set; }

	public IReadOnlyList<Ask> Asks
	{
		get
		{
			lock (_asks)
				return [.. _asks];
		}
	}

	public CommandMcpServerOptions Options(TimeSpan? timeout = null) =>
		new CommandMcpServerOptions { ApproveAsync = AskAsync, ApprovalTimeout = timeout ?? TimeSpan.FromSeconds(30) };

	public Ask Single()
	{
		Assert.HasCount(1, Asks);
		return Asks[0];
	}

	public void Answer(bool allow) => _held.SetResult(allow);

	private async Task<bool> AskAsync(CommandMcpApprovalRequest request, CancellationToken cancellationToken)
	{
		var ask = new Ask(CommandId: request.Command.Id, Arguments: request.Arguments, ClientName: request.ClientName, Token: cancellationToken);

		lock (_asks)
			_asks.Add(ask);

		if (NeverAnswers)
			await new TaskCompletionSource().Task;

		if (Hold)
			return await _held.Task.WaitAsync(cancellationToken);

		return Decide(ask);
	}

	public sealed record Ask(string CommandId, System.Text.Json.JsonElement? Arguments, string ClientName, CancellationToken Token);
}
