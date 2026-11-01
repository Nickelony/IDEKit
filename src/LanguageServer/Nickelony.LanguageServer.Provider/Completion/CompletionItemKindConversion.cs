using Nickelony.IDEKit.LanguageFeatures.Completion;
using Protocol = Nickelony.Lsp.Protocol;

namespace Nickelony.LanguageServer.Provider;

/// <summary>Maps the protocol completion kind onto the shared <see cref="CompletionItemKind"/> vocabulary.</summary>
/// <remarks>
/// It lives with the protocol boundary because the mapping pins protocol members, while the shared vocabulary itself stays protocol-free.
/// Every defined protocol member maps one-to-one onto a well-known member whose identifier matches the protocol name.
/// </remarks>
internal static class CompletionItemKindConversion
{
	/// <summary>Resolves a protocol completion kind to the corresponding well-known member.</summary>
	/// <param name="kind">The protocol completion kind, or <see langword="null"/> when the item omitted it.</param>
	/// <returns>The matching well-known member, or <see cref="CompletionItemKind.Generic"/> for an omitted or unrecognized kind.</returns>
	/// <remarks>
	/// An omitted or unrecognized value maps to <see cref="CompletionItemKind.Generic"/>, the presentation fallback, because the protocol defines
	/// no default kind.
	/// </remarks>
	internal static CompletionItemKind FromProtocol(Protocol.CompletionItemKind? kind)
	{
		return kind switch
		{
			Protocol.CompletionItemKind.Text => CompletionItemKind.Text,
			Protocol.CompletionItemKind.Method => CompletionItemKind.Method,
			Protocol.CompletionItemKind.Function => CompletionItemKind.Function,
			Protocol.CompletionItemKind.Constructor => CompletionItemKind.Constructor,
			Protocol.CompletionItemKind.Field => CompletionItemKind.Field,
			Protocol.CompletionItemKind.Variable => CompletionItemKind.Variable,
			Protocol.CompletionItemKind.Class => CompletionItemKind.Class,
			Protocol.CompletionItemKind.Interface => CompletionItemKind.Interface,
			Protocol.CompletionItemKind.Module => CompletionItemKind.Module,
			Protocol.CompletionItemKind.Property => CompletionItemKind.Property,
			Protocol.CompletionItemKind.Unit => CompletionItemKind.Unit,
			Protocol.CompletionItemKind.Value => CompletionItemKind.Value,
			Protocol.CompletionItemKind.Enum => CompletionItemKind.Enum,
			Protocol.CompletionItemKind.Keyword => CompletionItemKind.Keyword,
			Protocol.CompletionItemKind.Snippet => CompletionItemKind.Snippet,
			Protocol.CompletionItemKind.Color => CompletionItemKind.Color,
			Protocol.CompletionItemKind.File => CompletionItemKind.File,
			Protocol.CompletionItemKind.Reference => CompletionItemKind.Reference,
			Protocol.CompletionItemKind.Folder => CompletionItemKind.Folder,
			Protocol.CompletionItemKind.EnumMember => CompletionItemKind.EnumMember,
			Protocol.CompletionItemKind.Constant => CompletionItemKind.Constant,
			Protocol.CompletionItemKind.Struct => CompletionItemKind.Struct,
			Protocol.CompletionItemKind.Event => CompletionItemKind.Event,
			Protocol.CompletionItemKind.Operator => CompletionItemKind.Operator,
			Protocol.CompletionItemKind.TypeParameter => CompletionItemKind.TypeParameter,
			_ => CompletionItemKind.Generic,
		};
	}
}
