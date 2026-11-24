namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>What one find bar hands to another when a search moves from a document to the next.</summary>
/// <param name="Query">The query with its switches.</param>
/// <param name="ReplaceText">The text in the replace box.</param>
/// <param name="PreserveCase">Whether a replacement takes the case shape of its match.</param>
/// <param name="Scope">The scope; a scope inside one document does not move with a search.</param>
/// <param name="ShowReplace">Whether the replace row is shown.</param>
public sealed record FindBarState(FindQuery Query, string ReplaceText, bool PreserveCase, FindScopeKind Scope, bool ShowReplace = false);
