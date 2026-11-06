using Nickelony.CodeKit.LanguageFeatures.Completion;

namespace Nickelony.Lsp.Provider;

/// <summary>Maps the protocol insert-text mode onto the shared <see cref="CompletionInsertTextMode"/> vocabulary.</summary>
internal static class CompletionInsertTextModeConversion
{
	/// <summary>Resolves a protocol insert-text mode to the corresponding member.</summary>
	/// <param name="mode">The protocol mode, or <see langword="null"/> when neither the item nor the list defaults carried it.</param>
	/// <returns>
	/// The matching member, or <see cref="CompletionInsertTextMode.AdjustIndentation"/> for an omitted or unrecognized mode, because the protocol
	/// asks a client to adjust the indentation of an item that names no mode.
	/// </returns>
	internal static CompletionInsertTextMode FromProtocol(Protocol.InsertTextMode? mode)
	{
		return mode switch
		{
			Protocol.InsertTextMode.AsIs => CompletionInsertTextMode.AsIs,
			Protocol.InsertTextMode.AdjustIndentation => CompletionInsertTextMode.AdjustIndentation,
			_ => CompletionInsertTextMode.AdjustIndentation,
		};
	}
}
