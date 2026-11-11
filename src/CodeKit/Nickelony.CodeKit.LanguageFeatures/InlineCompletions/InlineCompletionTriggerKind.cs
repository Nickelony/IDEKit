namespace Nickelony.CodeKit.LanguageFeatures.InlineCompletions;

/// <summary>Names why an inline completion was requested.</summary>
public enum InlineCompletionTriggerKind
{
	/// <summary>The user asked for a suggestion explicitly.</summary>
	Invoked,

	/// <summary>The editor asked after a typing pause.</summary>
	Automatic,
}
