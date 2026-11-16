namespace Nickelony.CodeKit.LanguageFeatures.Completion;

/// <summary>
/// Writes a <see cref="CompletionItemKind"/> as its identifier and reads
/// it back through <see cref="CompletionItemKind.FromIdentifier(string)"/>.
/// </summary>
internal sealed class CompletionItemKindJsonConverter : IdentifierJsonConverter<CompletionItemKind>
{
	/// <inheritdoc/>
	protected override CompletionItemKind FromIdentifier(string identifier) => CompletionItemKind.FromIdentifier(identifier);

	/// <inheritdoc/>
	protected override string GetIdentifier(CompletionItemKind kind) => kind.Identifier;
}
