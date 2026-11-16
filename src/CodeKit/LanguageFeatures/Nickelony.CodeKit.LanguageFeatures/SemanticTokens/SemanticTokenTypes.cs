using System.Diagnostics.CodeAnalysis;

namespace Nickelony.CodeKit.LanguageFeatures.SemanticTokens;

/// <summary>Well-known semantic token types mirroring the LSP names.</summary>
/// <remarks>
/// A type is a semantic category, not a style: hosts map it to their own theme styles. Producers may supply additional
/// custom type names.
/// </remarks>
public static class SemanticTokenTypes
{
	/// <summary>The <c>namespace</c> token type.</summary>
	public const string Namespace = "namespace";

	/// <summary>The <c>type</c> token type.</summary>
	public const string Type = "type";

	/// <summary>The <c>class</c> token type.</summary>
	public const string Class = "class";

	/// <summary>The <c>enum</c> token type.</summary>
	public const string Enum = "enum";

	/// <summary>The <c>interface</c> token type.</summary>
	public const string Interface = "interface";

	/// <summary>The <c>struct</c> token type.</summary>
	public const string Struct = "struct";

	/// <summary>The <c>typeParameter</c> token type.</summary>
	public const string TypeParameter = "typeParameter";

	/// <summary>The <c>parameter</c> token type.</summary>
	public const string Parameter = "parameter";

	/// <summary>The <c>variable</c> token type.</summary>
	public const string Variable = "variable";

	/// <summary>The <c>property</c> token type.</summary>
	public const string Property = "property";

	/// <summary>The <c>enumMember</c> token type.</summary>
	public const string EnumMember = "enumMember";

	/// <summary>The <c>event</c> token type.</summary>
	public const string Event = "event";

	/// <summary>The <c>function</c> token type.</summary>
	public const string Function = "function";

	/// <summary>The <c>method</c> token type.</summary>
	public const string Method = "method";

	/// <summary>The <c>macro</c> token type.</summary>
	public const string Macro = "macro";

	/// <summary>The <c>keyword</c> token type.</summary>
	public const string Keyword = "keyword";

	/// <summary>The <c>modifier</c> token type.</summary>
	public const string Modifier = "modifier";

	/// <summary>The <c>comment</c> token type.</summary>
	public const string Comment = "comment";

	/// <summary>The <c>string</c> token type.</summary>
	[SuppressMessage("Design", "CA1720:Identifier contains type name", Justification = "The member name mirrors the LSP semantic token contract.")]
	public const string String = "string";

	/// <summary>The <c>number</c> token type.</summary>
	public const string Number = "number";

	/// <summary>The <c>regexp</c> token type.</summary>
	public const string Regexp = "regexp";

	/// <summary>The <c>operator</c> token type.</summary>
	public const string Operator = "operator";

	/// <summary>The <c>decorator</c> token type.</summary>
	public const string Decorator = "decorator";

	/// <summary>The <c>label</c> token type.</summary>
	public const string Label = "label";
}
