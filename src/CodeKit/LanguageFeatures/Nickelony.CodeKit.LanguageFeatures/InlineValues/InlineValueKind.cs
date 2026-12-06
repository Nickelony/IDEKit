namespace Nickelony.CodeKit.LanguageFeatures.InlineValues;

/// <summary>
/// Names how a host gets the text of an inline value, which decides whether the host asks its debugger for it.
/// </summary>
/// <remarks>
/// The enum can grow as a provider learns another way to name the text of an inline value, so a host that switches over
/// it keeps a default branch.
/// </remarks>
public enum InlineValueKind
{
	/// <summary>The value is the text the provider listed, so nothing is asked of the debugger.</summary>
	Text,

	/// <summary>
	/// The value is the content of the variable that the text of the value names, which the debugger looks up.
	/// </summary>
	VariableLookup,

	/// <summary>
	/// The value is the result of the expression that the text of the value holds, which the debugger evaluates.
	/// </summary>
	EvaluatableExpression,
}
