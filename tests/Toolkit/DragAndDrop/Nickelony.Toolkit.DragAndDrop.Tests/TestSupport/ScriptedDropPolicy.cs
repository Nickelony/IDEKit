namespace Nickelony.Toolkit.DragAndDrop.Tests;

/// <summary>A target policy whose answers a test scripts, and which records what the coordinator asked.</summary>
internal sealed class ScriptedDropPolicy : IDropPolicy
{
	public Func<DropRequest, DropDecision> DecideAnswer { get; set; } = _ => DropDecision.Accept(TransferEffects.Move);

	/// <summary>The work of a drop; when it is set, the drop ends when the task it returns does.</summary>
	public Func<DropRequest, Task<TransferResult>> DropWork { get; set; } = _ => Task.FromResult(TransferResult.Completed(TransferEffects.Move, []));

	public List<DropRequest> Decided { get; } = [];

	public List<DropRequest> Dropped { get; } = [];

	/// <summary>The token of each <see cref="DropAsync"/> call.</summary>
	public List<CancellationToken> Tokens { get; } = [];

	public DropDecision Decide(DropRequest request)
	{
		Decided.Add(request);
		return DecideAnswer(request);
	}

	public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
	{
		Dropped.Add(request);
		Tokens.Add(cancellationToken);

		return DropWork(request);
	}
}
