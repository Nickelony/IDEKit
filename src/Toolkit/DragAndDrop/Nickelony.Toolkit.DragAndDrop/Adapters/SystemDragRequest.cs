namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>
/// What an adapter needs to start the drag of the operating system once the pointer passed the drag threshold.
/// </summary>
/// <param name="Session">The session of the drag, which a target finds again through the descriptor.</param>
/// <param name="DescriptorText">The text to store under <see cref="DragHub.DescriptorFormatName"/>.</param>
/// <param name="FilePaths">
/// The paths to store as files, so a drop outside the application receives them; empty for none.
/// </param>
/// <param name="AllowedEffects">The effects the operating system may let a target apply.</param>
/// <param name="Label">The text of the drag preview.</param>
public sealed record SystemDragRequest(
	DragSession Session,
	string DescriptorText,
	IReadOnlyList<string> FilePaths,
	TransferEffects AllowedEffects,
	string Label
);
