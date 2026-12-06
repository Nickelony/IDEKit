namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Describes how a completion request was triggered, using the LSP <c>CompletionTriggerKind</c> mapping.
/// </summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined
/// range stays representable as an unnamed enum value; callers should treat unknown values like <see cref="Invoked"/>
/// when they cannot act on them.
/// The enum can grow as a later protocol version adds a trigger, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum CompletionTriggerKind
{
	/// <summary>Completion was invoked by the user or by a command; the wire value is <c>1</c>.</summary>
	Invoked = 1,

	/// <summary>Completion was triggered by a trigger character of the server; the wire value is <c>2</c>.</summary>
	TriggerCharacter = 2,

	/// <summary>Completion was requested again because the list was incomplete; the wire value is <c>3</c>.</summary>
	TriggerForIncompleteCompletions = 3,
}
