namespace Nickelony.CodeKit.Editor.Highlighting;

/// <summary>Configures a <c>RegexHighlightingDefinition</c>.</summary>
/// <remarks>
/// Because the record compares <see cref="GetCacheVersion"/> by delegate reference, two hooks records that behave identically
/// but carry distinct delegates compare unequal, so compare the members the caller cares about instead of relying
/// on record equality. The record carries no engine dependency, so a host can build one without referencing
/// a binding package, starting from <see cref="Default"/> and overriding only the members it needs.
/// </remarks>
public sealed record RegexHighlightingDefinitionHooks
{
	/// <summary>The hooks of a definition that builds its rule set once: no cache version.</summary>
	public static RegexHighlightingDefinitionHooks Default { get; } = new();

	/// <summary>
	/// A function whose return value, when it changes, rebuilds the main rule set;
	/// <see langword="null"/> builds the rule set once and never rebuilds it.
	/// </summary>
	public Func<int>? GetCacheVersion { get; init; }
}
