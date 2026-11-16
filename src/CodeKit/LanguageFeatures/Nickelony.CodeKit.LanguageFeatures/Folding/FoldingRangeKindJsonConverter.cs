namespace Nickelony.CodeKit.LanguageFeatures.Folding;

/// <summary>
/// Writes a <see cref="FoldingRangeKind"/> as its identifier and reads
/// it back through <see cref="FoldingRangeKind.FromIdentifier(string)"/>.
/// </summary>
internal sealed class FoldingRangeKindJsonConverter : IdentifierJsonConverter<FoldingRangeKind>
{
	/// <inheritdoc/>
	protected override FoldingRangeKind FromIdentifier(string identifier) => FoldingRangeKind.FromIdentifier(identifier);

	/// <inheritdoc/>
	protected override string GetIdentifier(FoldingRangeKind kind) => kind.Identifier;
}
