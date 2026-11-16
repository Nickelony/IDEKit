using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Maps the protocol folding-range kind string onto the shared <see cref="FoldingRangeKind"/> vocabulary.
/// </summary>
/// <remarks>
/// The protocol's kind is an open set of strings, so a kind that the protocol does not name stays a custom kind
/// instead of failing the range. The client capabilities advertise the kinds that the protocol names.
/// </remarks>
internal static class FoldingRangeKindConversion
{
	/// <summary>Resolves a protocol kind string to the corresponding kind.</summary>
	/// <param name="kind">The protocol kind, or <see langword="null"/> when the server sent none.</param>
	/// <returns>
	/// The well-known kind that <paramref name="kind"/> names, a custom kind
	/// of the same identifier when it names none, or <see cref="FoldingRangeKind.None"/> when <paramref name="kind"/>
	/// is <see langword="null"/> or blank.
	/// </returns>
	internal static FoldingRangeKind FromProtocol(string? kind) =>
		string.IsNullOrWhiteSpace(kind) ? FoldingRangeKind.None : FoldingRangeKind.FromIdentifier(kind);
}
