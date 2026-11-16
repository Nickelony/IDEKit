namespace Nickelony.CodeKit.LanguageFeatures.SemanticTokens;

/// <summary>Well-known semantic token modifiers mirroring the LSP names.</summary>
/// <remarks>
/// A modifier is an optional qualifier attached to a <see cref="SemanticToken"/>. Hosts and language packages
/// may declare additional custom modifier names.
/// </remarks>
public static class SemanticTokenModifiers
{
	/// <summary>The <c>declaration</c> modifier, which marks the declaration of a symbol.</summary>
	public const string Declaration = "declaration";

	/// <summary>The <c>definition</c> modifier, which marks the definition of a symbol.</summary>
	public const string Definition = "definition";

	/// <summary>The <c>readonly</c> modifier, which marks a variable or a member that cannot change.</summary>
	public const string Readonly = "readonly";

	/// <summary>
	/// The <c>static</c> modifier, which marks a symbol that belongs to its type, not to an instance.
	/// </summary>
	public const string Static = "static";

	/// <summary>The <c>deprecated</c> modifier, which marks a symbol that should no longer be used.</summary>
	public const string Deprecated = "deprecated";

	/// <summary>The <c>abstract</c> modifier, which marks a member without an implementation.</summary>
	public const string Abstract = "abstract";

	/// <summary>The <c>async</c> modifier, which marks an asynchronous symbol.</summary>
	public const string Async = "async";

	/// <summary>The <c>modification</c> modifier, which marks a write access to a variable.</summary>
	public const string Modification = "modification";

	/// <summary>The <c>documentation</c> modifier, which marks a documentation comment.</summary>
	public const string Documentation = "documentation";

	/// <summary>The <c>defaultLibrary</c> modifier, which marks a symbol of the language's default library.</summary>
	public const string DefaultLibrary = "defaultLibrary";
}
