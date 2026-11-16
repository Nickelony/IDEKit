using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.Lsp.Provider.Abstractions;

namespace Nickelony.Samples;

/// <summary>
/// The language-feature contracts the editor session consumes,
/// whichever implementation answers them; a missing contract leaves its feature off.
/// </summary>
/// <param name="Completion">Answers completion requests.</param>
/// <param name="Hover">Answers hover requests.</param>
/// <param name="SignatureHelp">Answers signature-help requests.</param>
/// <param name="CodeActions">Answers code-action requests.</param>
/// <param name="Diagnostics">
/// Answers diagnostics requests, or <see langword="null"/> when the implementation publishes diagnostics instead.
/// </param>
/// <param name="DiagnosticsSource">
/// Publishes diagnostics, or <see langword="null"/> when the implementation answers requests instead.
/// </param>
/// <param name="SemanticTokens">Publishes semantic tokens.</param>
/// <param name="Formatting">Answers formatting requests.</param>
/// <param name="RangeFormatting">Answers range formatting requests.</param>
/// <param name="OnTypeFormatting">
/// Answers on-type formatting requests, and names the characters that trigger them when it can.
/// </param>
/// <param name="Rename">Answers rename requests.</param>
/// <param name="Definitions">Answers definition requests.</param>
/// <param name="TypeDefinitions">Answers type definition requests.</param>
/// <param name="Declarations">Answers declaration requests.</param>
/// <param name="Implementations">Answers implementation requests.</param>
/// <param name="References">Answers reference requests.</param>
/// <param name="DocumentHighlights">Answers document highlight requests.</param>
/// <param name="SelectionRanges">Answers selection range requests, which grow and shrink the selection.</param>
/// <param name="DocumentLinks">Answers document link requests, which underline the ranges that open a file.</param>
/// <param name="InlayHints">
/// Answers inlay hint requests, which draw labels between the characters of the shown lines.
/// </param>
/// <param name="InlineCompletions">
/// Answers inline completion requests, which draw a suggestion as faded text after the caret.
/// </param>
/// <param name="CodeLenses">Answers code lens requests, which draw lines of text above the declarations.</param>
/// <param name="DocumentColors">
/// Answers document color requests, which draw a swatch in front of the text of each color.
/// </param>
/// <param name="LinkedEditing">
/// Answers linked editing requests, which keep the ranges that change together equal while the user types.
/// </param>
/// <param name="InlineValues">
/// Answers inline value requests, which draw the values of a stopped debugger at the end of the lines.
/// </param>
/// <param name="CallHierarchy">
/// Answers call hierarchy requests, which list the callers and the callees of a function level by level.
/// </param>
/// <param name="TypeHierarchy">
/// Answers type hierarchy requests, which list the supertypes and the subtypes of a type level by level.
/// </param>
/// <param name="DocumentSymbols">Answers the document-symbol requests of the outline.</param>
/// <param name="Folding">Answers the folding-range requests of the folding margin.</param>
/// <param name="ServerVersions">
/// Tells the editor which texts the language server received, so it can carry the tokens of the server
/// through later typing, or <see langword="null"/> when no language server answers.
/// </param>
internal sealed record SampleLanguageFeatures(
	ICompletionProvider? Completion = null,
	IHoverProvider? Hover = null,
	ISignatureHelpProvider? SignatureHelp = null,
	ICodeActionProvider? CodeActions = null,
	IDiagnosticsProvider? Diagnostics = null,
	IDiagnosticsSource? DiagnosticsSource = null,
	ISemanticTokensSource? SemanticTokens = null,
	IFormattingProvider? Formatting = null,
	IRangeFormattingProvider? RangeFormatting = null,
	IOnTypeFormattingProvider? OnTypeFormatting = null,
	IRenameProvider? Rename = null,
	IDefinitionProvider? Definitions = null,
	ITypeDefinitionProvider? TypeDefinitions = null,
	IDeclarationProvider? Declarations = null,
	IImplementationProvider? Implementations = null,
	IReferenceProvider? References = null,
	IDocumentHighlightProvider? DocumentHighlights = null,
	ISelectionRangeProvider? SelectionRanges = null,
	IDocumentLinkProvider? DocumentLinks = null,
	IInlayHintProvider? InlayHints = null,
	IInlineCompletionProvider? InlineCompletions = null,
	ICodeLensProvider? CodeLenses = null,
	IDocumentColorProvider? DocumentColors = null,
	ILinkedEditingRangeProvider? LinkedEditing = null,
	IInlineValueProvider? InlineValues = null,
	ICallHierarchyProvider? CallHierarchy = null,
	ITypeHierarchyProvider? TypeHierarchy = null,
	IDocumentSymbolProvider? DocumentSymbols = null,
	IFoldingRangeProvider? Folding = null,
	SampleServerVersions? ServerVersions = null
)
{
	/// <summary>No language features: the text is highlighted and edited, and nothing more.</summary>
	internal static SampleLanguageFeatures None { get; } = new();

	/// <summary>The in-process providers for the Lua-like sample language, which need no language server.</summary>
	/// <param name="openDocuments">
	/// Lists the open documents of the sample language with their current text, which a rename reaches
	/// besides the document it starts in.
	/// </param>
	internal static SampleLanguageFeatures CreateLua(Func<IReadOnlyList<(string DocumentId, string Text)>> openDocuments)
	{
		// The words of the open documents, the folds and the marks of the word at the caret come from the providers of the library that need no server.
		return new SampleLanguageFeatures(
			Completion: new KeywordCompletionProvider(
				SampleLocalProviders.CreateWordOptions(SampleDocumentKind.Lua, () => [.. openDocuments().Select(document => document.Text)])
			),

			DocumentHighlights: SampleLocalProviders.CreateHighlights(SampleDocumentKind.Lua),
			Folding: SampleLocalProviders.CreateFolding(SampleDocumentKind.Lua),
			Hover: new KeywordHoverProvider(),
			SignatureHelp: new FunctionSignatureHelpProvider(),
			CodeActions: new TrailingWhitespaceCodeActionProvider(),
			Diagnostics: new LuaDiagnosticsProvider(),
			SemanticTokens: new FunctionSemanticTokensSource(SampleServerOptions.ReadTokenDelay()),
			Rename: new IdentifierRenameProvider(openDocuments),
			Definitions: new DeclarationDefinitionProvider(),
			References: new IdentifierReferenceProvider(),
			DocumentLinks: new RequireLinkProvider(),
			InlayHints: new ParameterNameHintProvider(),
			InlineCompletions: new TemplateInlineCompletionProvider(),
			CodeLenses: new FunctionReferenceLensProvider(),
			DocumentColors: new HexColorProvider(),
			LinkedEditing: new IdentifierLinkedEditingProvider(),
			InlineValues: new LocalValueProvider(),
			CallHierarchy: new FunctionCallHierarchyProvider(),
			DocumentSymbols: new DeclarationDocumentSymbolProvider()
		);
	}

	/// <summary>
	/// The providers for a Markdown file: the outline of its headings, and a fold for the section below each of them.
	/// </summary>
	internal static SampleLanguageFeatures CreateMarkdown() =>
		new(DocumentSymbols: new MarkdownHeadingSymbolProvider(), Folding: new MarkdownHeadingFoldingProvider());

	/// <summary>
	/// The providers for a document of a language that no language server answers:
	/// the words of the open documents, the folds, the outline from regular expressions and the marks of the word
	/// at the caret, which the library provides for a host with no server.
	/// </summary>
	/// <param name="kind">The language of the document.</param>
	/// <param name="otherDocuments">
	/// Returns the texts of the open documents of the language, whose words the completion offers.
	/// </param>
	/// <remarks>
	/// The sample picks one answerer for each language: a language whose server runs gets <see cref="FromServer"/>,
	/// and any other gets these providers, so a server never answers beside them.
	/// </remarks>
	internal static SampleLanguageFeatures CreateLocal(SampleDocumentKind kind, Func<IReadOnlyList<string>> otherDocuments)
	{
		return new SampleLanguageFeatures(
			Completion: SampleLocalProviders.CreateWordCompletion(kind, otherDocuments),
			DocumentHighlights: SampleLocalProviders.CreateHighlights(kind),
			Folding: SampleLocalProviders.CreateFolding(kind),
			DocumentSymbols: SampleLocalProviders.CreateSymbols(kind)
		);
	}

	/// <summary>
	/// The providers for the settings file, which is plain JSON: the regular-expression checks
	/// and the trailing-whitespace fix, and the providers that need no server.
	/// </summary>
	internal static SampleLanguageFeatures CreateSettings(Func<IReadOnlyList<string>>? otherDocuments = null)
	{
		return CreateLocal(SampleDocumentKind.Json, otherDocuments ?? (static () => [])) with
		{
			CodeActions = new TrailingWhitespaceCodeActionProvider(),
			Diagnostics = new RegexDiagnosticsProvider(),
		};
	}

	/// <summary>
	/// The features of a language server provider: one object answers every contract and pushes diagnostics
	/// and semantic tokens.
	/// </summary>
	/// <param name="server">The provider that answers.</param>
	/// <param name="versions">
	/// The versions of the texts that the sample mirrors to the provider, or <see langword="null"/> for none.
	/// </param>
	/// <param name="onTypeFormatting">
	/// Answers the on-type formatting requests in place of <paramref name="server"/>, or <see langword="null"/> to let
	/// the server answer them.
	/// </param>
	internal static SampleLanguageFeatures FromServer(
		ILanguageServerFeatureProvider server,
		SampleServerVersions? versions = null,
		IOnTypeFormattingProvider? onTypeFormatting = null
	)
	{
		return new SampleLanguageFeatures(
			Completion: server,
			Hover: server,
			SignatureHelp: server,
			CodeActions: server,
			DiagnosticsSource: server,
			SemanticTokens: server,
			Formatting: server,
			RangeFormatting: server,
			OnTypeFormatting: onTypeFormatting ?? server,
			Rename: server,
			Definitions: server,
			TypeDefinitions: server,
			Declarations: server,
			Implementations: server,
			References: server,
			DocumentHighlights: server,
			SelectionRanges: server,
			DocumentLinks: server,
			// The inlay hints are a sibling contract that the provider also implements, so a host reads it with a type test.
			InlayHints: server as IInlayHintProvider,
			InlineCompletions: server as IInlineCompletionProvider,
			CodeLenses: server as ICodeLensProvider,
			DocumentColors: server as IDocumentColorProvider,
			LinkedEditing: server as ILinkedEditingRangeProvider,
			InlineValues: server as IInlineValueProvider,
			CallHierarchy: server as ICallHierarchyProvider,
			TypeHierarchy: server as ITypeHierarchyProvider,
			DocumentSymbols: server,
			Folding: server,
			ServerVersions: versions
		);
	}
}
