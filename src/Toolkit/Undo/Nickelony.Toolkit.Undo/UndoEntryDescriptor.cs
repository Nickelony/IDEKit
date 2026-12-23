namespace Nickelony.Toolkit.Undo;

/// <summary>What an entry says about itself, which changes when it comes to stand for more than its own change.</summary>
/// <param name="Description">The text of the change.</param>
/// <param name="Bytes">The number of bytes that the entry holds.</param>
internal sealed record UndoEntryDescriptor(string Description, long Bytes);
