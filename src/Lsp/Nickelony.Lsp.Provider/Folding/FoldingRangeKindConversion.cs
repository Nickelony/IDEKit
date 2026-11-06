using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.Lsp.Provider;

/// <summary>Maps the protocol folding-range kind string onto the shared <see cref="FoldingRangeKind"/> vocabulary.</summary>
/// <remarks>
/// The protocol's kind is an open set of strings, so a kind that this package does not know reads as <see cref="FoldingRangeKind.None"/>
/// instead of failing the range. The client capabilities advertise the kinds that this conversion maps.
/// </remarks>
internal static class FoldingRangeKindConversion
{
	private const string CommentKind = "comment";
	private const string ImportsKind = "imports";
	private const string RegionKind = "region";

	/// <summary>Resolves a protocol kind string to the corresponding member.</summary>
	/// <param name="kind">The protocol kind, or <see langword="null"/> when the server sent none.</param>
	/// <returns>
	/// The matching member, or <see cref="FoldingRangeKind.None"/> when <paramref name="kind"/> is none of the protocol's named kinds.
	/// </returns>
	internal static FoldingRangeKind FromProtocol(string? kind)
	{
		return kind switch
		{
			CommentKind => FoldingRangeKind.Comment,
			ImportsKind => FoldingRangeKind.Imports,
			RegionKind => FoldingRangeKind.Region,
			_ => FoldingRangeKind.None,
		};
	}
}
