namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Names why a <c>textDocument/inlineCompletion</c> request was made, using the LSP
/// <c>InlineCompletionTriggerKind</c> mapping.
/// </summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers.
/// The enum can grow as a later protocol version adds a trigger, which a read keeps as its number, so a host that
/// switches over it keeps a default branch.
/// </remarks>
public enum InlineCompletionTriggerKind
{
	/// <summary>The user asked for the completion explicitly.</summary>
	Invoked = 1,

	/// <summary>The client asked while the user typed.</summary>
	Automatic = 2,
}
