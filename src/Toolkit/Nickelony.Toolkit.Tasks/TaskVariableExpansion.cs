namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Holds the text that expanding the variables of a string produced, and the variables that nothing defined.
/// </summary>
/// <param name="Text">
/// The text with each defined variable replaced; an undefined variable stays in it as written.
/// </param>
/// <param name="UnresolvedVariables">
/// The names of the variables that nothing defined, each once, in the order they first appear.
/// </param>
public sealed record TaskVariableExpansion(string Text, IReadOnlyList<string> UnresolvedVariables)
{
	/// <summary>Whether every variable of the text was defined.</summary>
	public bool IsComplete => UnresolvedVariables.Count == 0;
}
