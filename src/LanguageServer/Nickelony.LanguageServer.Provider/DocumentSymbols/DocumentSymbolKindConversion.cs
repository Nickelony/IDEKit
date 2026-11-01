using Nickelony.IDEKit.LanguageFeatures.DocumentSymbols;
using Protocol = Nickelony.Lsp.Protocol;

namespace Nickelony.LanguageServer.Provider;

/// <summary>Maps the protocol symbol kind onto the shared <see cref="DocumentSymbolKind"/> vocabulary.</summary>
/// <remarks>
/// The mapping is explicit instead of a cast, so a value that a newer server sends and the protocol version of this package does not define
/// cannot leak an undefined member. The protocol defines no default symbol kind, so a caller chooses its own fallback instead of receiving
/// one silently.
/// </remarks>
internal static class DocumentSymbolKindConversion
{
	/// <summary>Attempts to resolve a protocol symbol kind to the corresponding member.</summary>
	/// <param name="kind">The protocol symbol kind.</param>
	/// <param name="mapped">Receives the matching member when the method returns <see langword="true"/>; otherwise, the default value.</param>
	/// <returns><see langword="true"/> when <paramref name="kind"/> is a defined protocol symbol kind; otherwise, <see langword="false"/>.</returns>
	internal static bool TryFromProtocol(Protocol.SymbolKind kind, out DocumentSymbolKind mapped)
	{
		DocumentSymbolKind? result = kind switch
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
			_ => null,
		};

		mapped = result.GetValueOrDefault();
		return result.HasValue;
	}
}
