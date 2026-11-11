#if AVALONIATREELIST
using Avalonia;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIATREELIST
/// <summary>A drag policy over <see cref="FakeViewNode"/> that accepts every drop and records what it saw.</summary>
internal sealed class ScriptedViewPolicy : ITreeListDragSourcePolicy<FakeViewNode, string>, ITreeListDropPolicy<FakeViewNode, string>
{
	public string SourceKind => "view-nodes";

	public List<DropOffer<FakeViewNode, string>> Dropped { get; } = [];

	public List<TransferResult> Completed { get; } = [];

	public TransferEffects GetAllowedEffects(IReadOnlyList<FakeViewNode> items) => TransferEffects.Move | TransferEffects.Copy;

	public string? GetDragLabel(IReadOnlyList<FakeViewNode> items) => null;

	public IReadOnlyList<string> GetFilePaths(IReadOnlyList<FakeViewNode> items) => [];

	public void HandleDragCompleted(TreeListDragSession session, TransferResult result) => Completed.Add(result);

	public DropDecision Decide(DropOffer<FakeViewNode, string> offer) => DropDecision.Accept(TransferEffects.Move) with { Hint = "Move here" };

	public Task<TransferResult> DropAsync(DropOffer<FakeViewNode, string> offer, DropDecision decision, CancellationToken cancellationToken)
	{
		Dropped.Add(offer);
		return Task.FromResult(TransferResult.Completed(TransferEffects.Move, offer.Payload.Session?.Keys ?? []));
	}
}
