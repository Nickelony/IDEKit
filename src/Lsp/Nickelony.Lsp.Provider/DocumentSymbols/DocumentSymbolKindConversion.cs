using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

namespace Nickelony.Lsp.Provider;

/// <summary>Maps the protocol symbol kind onto the shared <see cref="DocumentSymbolKind"/> vocabulary.</summary>
/// <remarks>
/// The mapping is explicit instead of a cast, so a value that a newer server sends and the protocol version
/// of this package does not define reads as <see cref="DocumentSymbolKind.Generic"/>, the presentation fallback,
/// instead of failing or posing as another kind.
/// </remarks>
internal static class DocumentSymbolKindConversion
{
	/// <summary>Resolves a protocol symbol kind to the corresponding well-known member.</summary>
	/// <param name="kind">The protocol symbol kind.</param>
	/// <returns>
	/// The matching well-known member, or <see cref="DocumentSymbolKind.Generic"/> for a value the protocol
	/// does not define.
	/// </returns>
	internal static DocumentSymbolKind FromProtocol(Protocol.SymbolKind kind)
	{
		return kind switch
		{
			Protocol.SymbolKind.File => DocumentSymbolKind.File,
			Protocol.SymbolKind.Module => DocumentSymbolKind.Module,
			Protocol.SymbolKind.Namespace => DocumentSymbolKind.Namespace,
			Protocol.SymbolKind.Package => DocumentSymbolKind.Package,
			Protocol.SymbolKind.Class => DocumentSymbolKind.Class,
			Protocol.SymbolKind.Method => DocumentSymbolKind.Method,
			Protocol.SymbolKind.Property => DocumentSymbolKind.Property,
			Protocol.SymbolKind.Field => DocumentSymbolKind.Field,
			Protocol.SymbolKind.Constructor => DocumentSymbolKind.Constructor,
			Protocol.SymbolKind.Enum => DocumentSymbolKind.Enum,
			Protocol.SymbolKind.Interface => DocumentSymbolKind.Interface,
			Protocol.SymbolKind.Function => DocumentSymbolKind.Function,
			Protocol.SymbolKind.Variable => DocumentSymbolKind.Variable,
			Protocol.SymbolKind.Constant => DocumentSymbolKind.Constant,
			Protocol.SymbolKind.String => DocumentSymbolKind.String,
			Protocol.SymbolKind.Number => DocumentSymbolKind.Number,
			Protocol.SymbolKind.Boolean => DocumentSymbolKind.Boolean,
			Protocol.SymbolKind.Array => DocumentSymbolKind.Array,
			Protocol.SymbolKind.Object => DocumentSymbolKind.Object,
			Protocol.SymbolKind.Key => DocumentSymbolKind.Key,
			Protocol.SymbolKind.Null => DocumentSymbolKind.Null,
			Protocol.SymbolKind.EnumMember => DocumentSymbolKind.EnumMember,
			Protocol.SymbolKind.Struct => DocumentSymbolKind.Struct,
			Protocol.SymbolKind.Event => DocumentSymbolKind.Event,
			Protocol.SymbolKind.Operator => DocumentSymbolKind.Operator,
			Protocol.SymbolKind.TypeParameter => DocumentSymbolKind.TypeParameter,
			_ => DocumentSymbolKind.Generic,
		};
	}
}
