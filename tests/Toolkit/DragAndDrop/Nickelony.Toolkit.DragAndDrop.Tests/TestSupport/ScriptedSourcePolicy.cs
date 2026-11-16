namespace Nickelony.Toolkit.DragAndDrop.Tests;

/// <summary>A source policy whose answers a test scripts, and which records how each drag ended.</summary>
internal sealed class ScriptedSourcePolicy : IDragSourcePolicy
{
	public string SourceKind { get; set; } = "things";

	public TransferEffects AllowedEffects { get; set; } = TransferEffects.Move | TransferEffects.Copy;

	public string? Label { get; set; }

	public IReadOnlyList<string> Files { get; set; } = [];

	/// <summary>
	/// The items the policy drags instead of the ones the control found, or <see langword="null"/> to drag the ones
	/// it found.
	/// </summary>
	public IReadOnlyList<object>? Items { get; set; }

	public List<TransferResult> Completed { get; } = [];

	public IReadOnlyList<object> GetItems(DragSourceRequest request) => Items ?? request.Items;

	public TransferEffects GetAllowedEffects(IReadOnlyList<object> items) => AllowedEffects;

	public string? GetDragLabel(IReadOnlyList<object> items) => Label;

	public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items) => Files;

	public void HandleDragCompleted(DragSession session, TransferResult result) => Completed.Add(result);
}
