namespace Nickelony.CodeKit.LanguageFeatures.Completion;

/// <summary>Describes an additional annotation attached to a completion item.</summary>
/// <remarks>
/// The values mirror the LSP <c>CompletionItemTag</c> numbers, so a provider maps a protocol tag one-to-one and ignores
/// one the library does not define. Hosts decide presentation: a renderer for <see cref="Deprecated"/> conventionally
/// strikes the label through while keeping the item selectable and committable.
/// The enum can grow as a completion item gains another annotation, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum CompletionItemTag
{
	/// <summary>The item is deprecated, usually drawn struck through.</summary>
	Deprecated = 1,
}
