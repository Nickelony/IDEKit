namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>A drag policy whose answers a test scripts, and which records what the coordinator asked.</summary>
internal sealed class ScriptedDragPolicy : IDragSourcePolicy, IDropPolicy
{
	public string SourceKind { get; set; } = "nodes";

	public TransferEffects AllowedEffects { get; set; } = TransferEffects.Move | TransferEffects.Copy;

	public string? Label { get; set; }

	public IReadOnlyList<string> Files { get; set; } = [];

	public Func<DropRequest, DropDecision> DecideAnswer { get; set; } = _ => DropDecision.Accept(TransferEffects.Move);

	public Func<DropRequest, TransferResult> DropAnswer { get; set; } = _ => TransferResult.Completed(TransferEffects.Move, []);

	/// <summary>
	/// The work of a drop that ends when the test says so; when set, it replaces <see cref="DropAnswer"/>.
	/// </summary>
	public Func<Task<TransferResult>>? DropWork { get; set; }

	public List<DropRequest> Decided { get; } = [];

	public List<DropRequest> Dropped { get; } = [];

	public List<TransferResult> Completed { get; } = [];

	public IReadOnlyList<object> GetItems(DragSourceRequest request) => request.Items;

	public TransferEffects GetAllowedEffects(IReadOnlyList<object> items) => AllowedEffects;

	public string? GetDragLabel(IReadOnlyList<object> items) => Label;

	public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items) => Files;

	public void HandleDragCompleted(DragSession session, TransferResult result) => Completed.Add(result);

	public DropDecision Decide(DropRequest request)
	{
		Decided.Add(request);
		return DecideAnswer(request);
	}

	public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
	{
		Dropped.Add(request);
		return DropWork is { } work ? work() : Task.FromResult(DropAnswer(request));
	}
}
