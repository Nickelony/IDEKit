namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>What the command that runs an editor command by its id answers.</summary>
/// <param name="Id">The id of the editor command that ran.</param>
internal sealed record RanEditorCommandReading(string Id);
