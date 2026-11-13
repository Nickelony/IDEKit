#if AVALONIATREELIST
using Avalonia;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIATREELIST
/// <summary>A drag policy over <see cref="FakeViewNode"/> that accepts every drop and records what it saw.</summary>
internal sealed class ScriptedViewPolicy : IDragSourcePolicy, IDropPolicy
{
	public string SourceKind => "view-nodes";

	public List<DropRequest> Dropped { get; } = [];

	public List<TransferResult> Completed { get; } = [];

	public IReadOnlyList<object> GetItems(DragSourceRequest request) => request.Items;

	public TransferEffects GetAllowedEffects(IReadOnlyList<object> items) => TransferEffects.Move | TransferEffects.Copy;

	public string? GetDragLabel(IReadOnlyList<object> items) => null;

	public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items) => [];

	public void HandleDragCompleted(DragSession session, TransferResult result) => Completed.Add(result);

	public DropDecision Decide(DropRequest request) => DropDecision.Accept(TransferEffects.Move) with { Hint = "Move here" };

	public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
	{
		Dropped.Add(request);
		return Task.FromResult(TransferResult.Completed(TransferEffects.Move, request.Payload.Session?.Keys ?? []));
	}
}
