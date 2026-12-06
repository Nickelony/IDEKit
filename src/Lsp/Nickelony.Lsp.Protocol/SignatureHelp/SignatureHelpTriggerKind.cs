namespace Nickelony.Lsp.Protocol;

/// <summary>Describes how a signature-help request was triggered.</summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined
/// range stays representable as an unnamed enum value; callers should treat unknown values like <see cref="Invoked"/>
/// when they cannot act on them.
/// The enum can grow as a later protocol version adds a trigger, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum SignatureHelpTriggerKind
{
	/// <summary>Signature help was invoked by the user or a command; the wire value is <c>1</c>.</summary>
	Invoked = 1,

	/// <summary>Signature help was triggered by a trigger character; the wire value is <c>2</c>.</summary>
	TriggerCharacter = 2,

	/// <summary>Signature help was triggered by the caret moving or by the document content changing.</summary>
	ContentChange = 3,
}
