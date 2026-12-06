namespace Nickelony.CodeKit.LanguageFeatures.InlineCompletions;

/// <summary>Names why an inline completion was requested.</summary>
/// <remarks>
/// The set is closed because an inline completion is requested by the user or by the editor as the user types, so a
/// <see langword="switch"/> over it needs no default branch.
/// </remarks>
public enum InlineCompletionTriggerKind
{
	/// <summary>The user asked for a suggestion explicitly.</summary>
	Invoked,

	/// <summary>The editor asked after a typing pause.</summary>
	Automatic,
}
