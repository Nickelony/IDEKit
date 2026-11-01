using Nickelony.IDEKit.LanguageFeatures.Markup;
using Protocol = Nickelony.Lsp.Protocol;

namespace Nickelony.LanguageServer.Provider;

/// <summary>Maps the protocol markup kind onto the shared <see cref="MarkupKind"/> vocabulary and back.</summary>
internal static class MarkupKindConversion
{
	/// <summary>Resolves a protocol markup kind to the corresponding member.</summary>
	/// <param name="kind">The protocol markup kind.</param>
	/// <returns>
	/// The matching member, or <see cref="MarkupKind.PlainText"/> for a value the protocol does not define, because the protocol reads
	/// an unrecognized kind as plain text.
	/// </returns>
	internal static MarkupKind FromProtocol(Protocol.MarkupKind kind)
	{
		return kind switch
		{
			Protocol.MarkupKind.PlainText => MarkupKind.PlainText,
			Protocol.MarkupKind.Markdown => MarkupKind.Markdown,
			_ => MarkupKind.PlainText,
		};
	}

	/// <summary>Resolves a shared markup kind to the corresponding protocol member.</summary>
	/// <param name="kind">The shared markup kind.</param>
	/// <returns>The matching protocol member, or <see cref="Protocol.MarkupKind.PlainText"/> for a value the vocabulary does not define.</returns>
	internal static Protocol.MarkupKind ToProtocol(MarkupKind kind)
	{
		return kind switch
		{
			MarkupKind.PlainText => Protocol.MarkupKind.PlainText,
			MarkupKind.Markdown => Protocol.MarkupKind.Markdown,
			_ => Protocol.MarkupKind.PlainText,
		};
	}
}
