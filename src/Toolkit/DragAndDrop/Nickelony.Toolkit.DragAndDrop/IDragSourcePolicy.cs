namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>The rules of a host for what a control lets the user drag out.</summary>
/// <remarks>
/// The items are objects, because the attached property of a control cannot be generic, so one policy class serves
/// a list box and a tree list. A policy reads the items with a cast or <c>OfType</c>. Members added after 1.0 arrive
/// as default interface members, so a policy that the host wrote keeps compiling.
/// </remarks>
public interface IDragSourcePolicy
{
	/// <summary>
	/// The host's name for the kind of items the control holds, such as <c>"files"</c>; a target reads it to decide
	/// what it accepts.
	/// </summary>
	string SourceKind { get; }

	/// <summary>Returns the items to drag.</summary>
	/// <param name="request">The pressed element and the items the control found.</param>
	/// <returns>
	/// The items; a policy that drags what the control found returns <see cref="DragSourceRequest.Items"/>.
	/// </returns>
	/// <remarks>Runs on the UI thread.</remarks>
	IReadOnlyList<object> GetItems(DragSourceRequest request);

	/// <summary>
	/// Returns the effects a target may apply to the items; a read-only source offers
	/// <see cref="TransferEffects.Copy"/> only.
	/// </summary>
	/// <param name="items">The items to drag.</param>
	/// <remarks>Runs on the UI thread.</remarks>
	TransferEffects GetAllowedEffects(IReadOnlyList<object> items);

	/// <summary>Returns the text of the drag preview.</summary>
	/// <param name="items">The items to drag.</param>
	/// <returns>
	/// The text, or <see langword="null"/> for the label of the item when one item is dragged and the count text of
	/// <see cref="DragOptions.ItemCountFormat"/> when several are.
	/// </returns>
	/// <remarks>Runs on the UI thread.</remarks>
	string? GetDragLabel(IReadOnlyList<object> items);

	/// <summary>
	/// Returns the paths of the files the items stand for, so a drop outside the application receives them.
	/// </summary>
	/// <param name="items">The items to drag.</param>
	/// <returns>The paths; empty for items that are no files.</returns>
	/// <remarks>Runs on the UI thread.</remarks>
	IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items);

	/// <summary>
	/// Learns how a drag ended; for a target in this process it is the real result, possibly long after the operating
	/// system ended the drag.
	/// </summary>
	/// <param name="session">The session of the drag.</param>
	/// <param name="result">
	/// What the drop did. For a target in another application the outcome is
	/// <see cref="TransferOutcome.Reported"/>, only the effect the system reported is known,
	/// and a source deletes nothing because of a reported move.
	/// </param>
	/// <remarks>Runs on the UI thread.</remarks>
	void OnDragCompleted(DragSession session, TransferResult result);
}
