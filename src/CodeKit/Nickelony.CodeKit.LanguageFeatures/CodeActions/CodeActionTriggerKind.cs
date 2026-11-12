namespace Nickelony.CodeKit.LanguageFeatures.CodeActions;

/// <summary>Names why code actions were requested.</summary>
/// <remarks>
/// A server that tells the two apart returns fewer actions for an <see cref="Automatic"/> request, which the editor sends as the caret moves,
/// than for an <see cref="Invoked"/> one.
/// </remarks>
public enum CodeActionTriggerKind
{
	/// <summary>The user asked for code actions, for example through a menu or a key.</summary>
	Invoked,

	/// <summary>The editor asked without the user asking, for example after the caret moved and settled.</summary>
	Automatic,
}
