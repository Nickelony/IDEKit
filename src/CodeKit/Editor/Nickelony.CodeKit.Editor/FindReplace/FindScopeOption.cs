namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>One entry of the list of scopes of a find bar.</summary>
/// <param name="Kind">The scope that the entry chooses.</param>
/// <param name="Label">The text of the entry, which a block names after itself.</param>
public sealed record FindScopeOption(FindScopeKind Kind, string Label)
{
	/// <inheritdoc/>
	public override string ToString() => Label;
}
