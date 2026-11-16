namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Describes which features the connected language server advertises, as one immutable snapshot.</summary>
/// <remarks>
/// <para>
/// A flag is <see langword="false"/>
/// before the first successful start, while the provider is not available, and after disposal,
/// so a host reads the snapshot again after <see cref="ILanguageServerCapabilitiesSource.CapabilitiesChanged"/>
/// instead of treating <see langword="false"/> as final. A feature the server
/// does not advertise returns its documented fallback rather than failing. The provider sends no request
/// for a feature whose flag is <see langword="false"/>, except hover, definition, completion and signature help,
/// which it sends anyway, so for those a flag gates presentation, not the request.
/// </para>
/// <para>
/// The snapshot
/// carries a flag for each feature a host can offer or hide. The trigger characters tell a host which typed characters
/// open completion and signature help, which differ by server. The concrete <c>LanguageServerFeatureProvider</c>
/// also answers them through <see cref="CodeKit.LanguageFeatures.Completion.ICompletionTriggerCharacters"/>
/// and <see cref="CodeKit.LanguageFeatures.SignatureHelp.ISignatureHelpTriggerCharacters"/>,
/// which the editor controllers read. A decorator or a fake of <see cref="ILanguageServerFeatureProvider"/> answers
/// neither unless it implements them itself, so it opens no completion on the server's characters.
/// </para>
/// <para>
/// Equality compares every flag and each trigger-character list by content, element by element in order,
/// so a host that reads the snapshot again after a change event compares it with the one it kept to learn
/// whether anything changed.
/// </para>
/// </remarks>
public sealed record LanguageServerFeatureProviderCapabilities
{
	/// <summary>The snapshot of a provider that is not available: no feature is advertised.</summary>
	public static LanguageServerFeatureProviderCapabilities None { get; } = new();

	/// <summary>Indicates whether the server advertises hover.</summary>
	public bool SupportsHover { get; init; }

	/// <summary>Indicates whether the server advertises definition lookup.</summary>
	public bool SupportsDefinition { get; init; }

	/// <summary>Indicates whether the server advertises type definition lookup.</summary>
	public bool SupportsTypeDefinition { get; init; }

	/// <summary>Indicates whether the server advertises declaration lookup.</summary>
	public bool SupportsDeclaration { get; init; }

	/// <summary>Indicates whether the server advertises implementation lookup.</summary>
	public bool SupportsImplementation { get; init; }

	/// <summary>Indicates whether the server advertises signature help.</summary>
	public bool SupportsSignatureHelp { get; init; }

	/// <summary>Indicates whether the server advertises find references.</summary>
	public bool SupportsReferences { get; init; }

	/// <summary>Indicates whether the server advertises document highlights.</summary>
	public bool SupportsDocumentHighlight { get; init; }

	/// <summary>Indicates whether the server advertises selection ranges.</summary>
	public bool SupportsSelectionRange { get; init; }

	/// <summary>Indicates whether the server advertises document links.</summary>
	public bool SupportsDocumentLinks { get; init; }

	/// <summary>Indicates whether the server advertises inlay hints.</summary>
	public bool SupportsInlayHints { get; init; }

	/// <summary>Indicates whether the server advertises inline completions.</summary>
	public bool SupportsInlineCompletion { get; init; }

	/// <summary>Indicates whether the server advertises code lenses.</summary>
	public bool SupportsCodeLenses { get; init; }

	/// <summary>Indicates whether the server advertises document colors.</summary>
	public bool SupportsDocumentColors { get; init; }

	/// <summary>Indicates whether the server advertises linked editing ranges.</summary>
	public bool SupportsLinkedEditing { get; init; }

	/// <summary>Indicates whether the server advertises inline values.</summary>
	public bool SupportsInlineValues { get; init; }

	/// <summary>Indicates whether the server advertises the call hierarchy.</summary>
	public bool SupportsCallHierarchy { get; init; }

	/// <summary>Indicates whether the server advertises the type hierarchy.</summary>
	public bool SupportsTypeHierarchy { get; init; }

	/// <summary>Indicates whether the server advertises rename.</summary>
	public bool SupportsRename { get; init; }

	/// <summary>Indicates whether the server advertises the check that precedes a rename.</summary>
	/// <remarks>
	/// A host asks the provider to prepare a rename whatever this flag says: a server without it is answered
	/// with the identifier at the offset. The flag tells a host whether the server vets the position.
	/// </remarks>
	public bool SupportsPrepareRename { get; init; }

	/// <summary>Indicates whether the server advertises completion.</summary>
	public bool SupportsCompletion { get; init; }

	/// <summary>Indicates whether the server advertises code actions.</summary>
	public bool SupportsCodeActions { get; init; }

	/// <summary>Indicates whether the server advertises document symbols.</summary>
	public bool SupportsDocumentSymbols { get; init; }

	/// <summary>Indicates whether the server advertises workspace symbols.</summary>
	public bool SupportsWorkspaceSymbols { get; init; }

	/// <summary>Indicates whether the server advertises document formatting.</summary>
	public bool SupportsFormatting { get; init; }

	/// <summary>Indicates whether the server advertises formatting of a range.</summary>
	public bool SupportsRangeFormatting { get; init; }

	/// <summary>Indicates whether the server advertises formatting as a character is typed.</summary>
	public bool SupportsOnTypeFormatting { get; init; }

	/// <summary>Indicates whether the server advertises folding ranges.</summary>
	public bool SupportsFoldingRanges { get; init; }

	/// <summary>Indicates whether the server advertises the semantic tokens of a whole document.</summary>
	public bool SupportsSemanticTokensFull { get; init; }

	/// <summary>Indicates whether the server advertises the semantic tokens of a range of a document.</summary>
	public bool SupportsSemanticTokensRange { get; init; }

	/// <summary>The characters that the server opens completion on when they are typed.</summary>
	public IReadOnlyList<string> CompletionTriggerCharacters { get; init; } = [];

	/// <summary>The characters that the server formats on when they are typed.</summary>
	public IReadOnlyList<string> OnTypeFormattingTriggerCharacters { get; init; } = [];

	/// <summary>The characters that the server opens signature help on when they are typed.</summary>
	public IReadOnlyList<string> SignatureHelpTriggerCharacters { get; init; } = [];

	/// <summary>The characters that the server updates signature help on when it is already open.</summary>
	public IReadOnlyList<string> SignatureHelpRetriggerCharacters { get; init; } = [];

	/// <summary>
	/// Determines whether the other snapshot advertises the same features and the same trigger characters
	/// in the same order.
	/// </summary>
	/// <param name="other">The snapshot to compare with.</param>
	/// <returns>
	/// <see langword="true"/> when every flag is equal and each list holds equal strings
	/// in the same order; otherwise, <see langword="false"/>.
	/// </returns>
	public bool Equals(LanguageServerFeatureProviderCapabilities? other)
	{
		if (other is null)
			return false;

		if (ReferenceEquals(this, other))
			return true;

		return SupportsHover == other.SupportsHover
			&& SupportsDefinition == other.SupportsDefinition
			&& SupportsTypeDefinition == other.SupportsTypeDefinition
			&& SupportsDeclaration == other.SupportsDeclaration
			&& SupportsImplementation == other.SupportsImplementation
			&& SupportsSignatureHelp == other.SupportsSignatureHelp
			&& SupportsReferences == other.SupportsReferences
			&& SupportsDocumentHighlight == other.SupportsDocumentHighlight
			&& SupportsSelectionRange == other.SupportsSelectionRange
			&& SupportsDocumentLinks == other.SupportsDocumentLinks
			&& SupportsInlayHints == other.SupportsInlayHints
			&& SupportsInlineCompletion == other.SupportsInlineCompletion
			&& SupportsCodeLenses == other.SupportsCodeLenses
			&& SupportsDocumentColors == other.SupportsDocumentColors
			&& SupportsLinkedEditing == other.SupportsLinkedEditing
			&& SupportsInlineValues == other.SupportsInlineValues
			&& SupportsCallHierarchy == other.SupportsCallHierarchy
			&& SupportsTypeHierarchy == other.SupportsTypeHierarchy
			&& SupportsRename == other.SupportsRename
			&& SupportsPrepareRename == other.SupportsPrepareRename
			&& SupportsCompletion == other.SupportsCompletion
			&& SupportsCodeActions == other.SupportsCodeActions
			&& SupportsDocumentSymbols == other.SupportsDocumentSymbols
			&& SupportsWorkspaceSymbols == other.SupportsWorkspaceSymbols
			&& SupportsFormatting == other.SupportsFormatting
			&& SupportsRangeFormatting == other.SupportsRangeFormatting
			&& SupportsOnTypeFormatting == other.SupportsOnTypeFormatting
			&& SupportsFoldingRanges == other.SupportsFoldingRanges
			&& SupportsSemanticTokensFull == other.SupportsSemanticTokensFull
			&& SupportsSemanticTokensRange == other.SupportsSemanticTokensRange
			&& CompletionTriggerCharacters.SequenceEqual(other.CompletionTriggerCharacters)
			&& OnTypeFormattingTriggerCharacters.SequenceEqual(other.OnTypeFormattingTriggerCharacters)
			&& SignatureHelpTriggerCharacters.SequenceEqual(other.SignatureHelpTriggerCharacters)
			&& SignatureHelpRetriggerCharacters.SequenceEqual(other.SignatureHelpRetriggerCharacters);
	}

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		var hash = new HashCode();

		hash.Add(SupportsHover);
		hash.Add(SupportsDefinition);
		hash.Add(SupportsTypeDefinition);
		hash.Add(SupportsDeclaration);
		hash.Add(SupportsImplementation);
		hash.Add(SupportsSignatureHelp);
		hash.Add(SupportsReferences);
		hash.Add(SupportsDocumentHighlight);
		hash.Add(SupportsSelectionRange);
		hash.Add(SupportsDocumentLinks);
		hash.Add(SupportsInlayHints);
		hash.Add(SupportsInlineCompletion);
		hash.Add(SupportsCodeLenses);
		hash.Add(SupportsDocumentColors);
		hash.Add(SupportsLinkedEditing);
		hash.Add(SupportsInlineValues);
		hash.Add(SupportsCallHierarchy);
		hash.Add(SupportsTypeHierarchy);
		hash.Add(SupportsRename);
		hash.Add(SupportsPrepareRename);
		hash.Add(SupportsCompletion);
		hash.Add(SupportsCodeActions);
		hash.Add(SupportsDocumentSymbols);
		hash.Add(SupportsWorkspaceSymbols);
		hash.Add(SupportsFormatting);
		hash.Add(SupportsRangeFormatting);
		hash.Add(SupportsOnTypeFormatting);
		hash.Add(SupportsFoldingRanges);
		hash.Add(SupportsSemanticTokensFull);
		hash.Add(SupportsSemanticTokensRange);

		AddItems(ref hash, CompletionTriggerCharacters);
		AddItems(ref hash, OnTypeFormattingTriggerCharacters);
		AddItems(ref hash, SignatureHelpTriggerCharacters);
		AddItems(ref hash, SignatureHelpRetriggerCharacters);

		return hash.ToHashCode();
	}

	// The count goes in first so that the boundary between two lists changes the code.
	private static void AddItems(ref HashCode hash, IReadOnlyList<string> items)
	{
		hash.Add(items.Count);

		foreach (string item in items)
			hash.Add(item);
	}
}
