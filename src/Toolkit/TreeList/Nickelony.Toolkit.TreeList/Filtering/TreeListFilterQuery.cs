namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// What a filter asks of the labels of a tree: the text the user typed and how a label has to match it.
/// </summary>
/// <param name="Text">The filter text, which is not empty when a source is asked to search.</param>
/// <param name="Mode">How a label matches the text.</param>
public sealed record TreeListFilterQuery(string Text, TreeListFilterMode Mode);
