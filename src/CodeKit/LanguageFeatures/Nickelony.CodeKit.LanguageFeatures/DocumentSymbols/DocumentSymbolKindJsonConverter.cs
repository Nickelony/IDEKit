namespace Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

/// <summary>
/// Writes a <see cref="DocumentSymbolKind"/> as its identifier and reads
/// it back through <see cref="DocumentSymbolKind.FromIdentifier(string)"/>.
/// </summary>
internal sealed class DocumentSymbolKindJsonConverter : IdentifierJsonConverter<DocumentSymbolKind>
{
	/// <inheritdoc/>
	protected override DocumentSymbolKind FromIdentifier(string identifier) => DocumentSymbolKind.FromIdentifier(identifier);

	/// <inheritdoc/>
	protected override string GetIdentifier(DocumentSymbolKind kind) => kind.Identifier;
}
