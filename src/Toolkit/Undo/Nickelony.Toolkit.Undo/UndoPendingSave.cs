namespace Nickelony.Toolkit.Undo;

/// <summary>A save that the host has begun and not ended.</summary>
/// <param name="list">The history of the document.</param>
/// <param name="content">What the save holds while the host reads the document.</param>
internal sealed class UndoPendingSave(UndoStepList list, UndoOpenChange content)
{
	internal UndoStepList List => list;

	internal UndoOpenChange Content => content;

	/// <summary>Whether the host still reads the document, which a change makes useless.</summary>
	internal bool IsReading { get; set; } = true;

	/// <summary>The revision of the history when the host began to read.</summary>
	internal long Revision { get; } = list.Revision;

	/// <summary>Shows the save as something in progress, also after it let go of the places.</summary>
	internal UndoStep ToStep() => new(list, node: null, content.Description, [content.Author], UndoPlaces.Everything);
}
