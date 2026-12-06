namespace Nickelony.Lsp.Protocol;

/// <summary>Describes why a code-action request was sent, using the LSP <c>CodeActionTriggerKind</c> mapping.</summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined range stays
/// representable as an unnamed enum value; a server treats a request it cannot classify like <see cref="Invoked"/>.
/// The enum can grow as a later protocol version adds a trigger, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum CodeActionTriggerKind
{
	/// <summary>The user asked for code actions, for example through a menu or a key.</summary>
	Invoked = 1,

	/// <summary>The client requested code actions without the user asking, for example as the caret moved.</summary>
	Automatic = 2,
}
