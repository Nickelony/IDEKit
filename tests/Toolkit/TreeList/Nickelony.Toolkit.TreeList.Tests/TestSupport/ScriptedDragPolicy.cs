namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>A drag policy over <see cref="FakeNode"/> whose answers a test scripts, and which records what the coordinator asked.</summary>
internal sealed class ScriptedDragPolicy : ITreeListDragSourcePolicy<FakeNode, string>, ITreeListDropPolicy<FakeNode, string>
{
	public string SourceKind { get; set; } = "nodes";

	public TransferEffects AllowedEffects { get; set; } = TransferEffects.Move | TransferEffects.Copy;

	public string? Label { get; set; }

	public IReadOnlyList<string> Files { get; set; } = [];

	public Func<DropOffer<FakeNode, string>, DropDecision> DecideAnswer { get; set; } = _ => DropDecision.Accept(TransferEffects.Move);

	public Func<DropOffer<FakeNode, string>, TransferResult> DropAnswer { get; set; } = _ => TransferResult.Completed(TransferEffects.Move, []);

	public List<DropOffer<FakeNode, string>> Decided { get; } = [];

	public List<DropOffer<FakeNode, string>> Dropped { get; } = [];

	public List<TransferResult> Completed { get; } = [];

	public TransferEffects GetAllowedEffects(IReadOnlyList<FakeNode> items) => AllowedEffects;

	public string? GetDragLabel(IReadOnlyList<FakeNode> items) => Label;

	public IReadOnlyList<string> GetFilePaths(IReadOnlyList<FakeNode> items) => Files;

	public void HandleDragCompleted(TreeListDragSession session, TransferResult result) => Completed.Add(result);

	public DropDecision Decide(DropOffer<FakeNode, string> offer)
	{
		Decided.Add(offer);
		return DecideAnswer(offer);
	}

	public Task<TransferResult> DropAsync(DropOffer<FakeNode, string> offer, DropDecision decision, CancellationToken cancellationToken)
	{
		Dropped.Add(offer);
		return Task.FromResult(DropAnswer(offer));
	}
}
