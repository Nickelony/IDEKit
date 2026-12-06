using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Languages;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.Samples;

/// <summary>
/// The providers of the sample that need no language server.
/// </summary>
/// <remarks>
/// The providers are the words of the open documents, the folds by markers, brackets and indentation, an outline from
/// regular expressions, and the marks of the word at the caret.
/// A document gets these providers while no language server answers its language, and the server
/// replaces all of them when it starts, so no feature is answered twice. The words and the folds of Lua follow
/// its language configuration; the other languages are described here, in code.
/// </remarks>
internal static class SampleLocalProviders
{
	private const int TabSize = 4;

	private static readonly TimeSpan s_matchTimeout = TimeSpan.FromMilliseconds(250);

	private static readonly RegexSymbolRule[] s_cSharpSymbols =
	[
		Rule(
			@"^[ \t]*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|unsafe|file|new)[ \t]+)*(?:class|record)[ \t]+(?<name>\w+)",
			DocumentSymbolKind.Class
		),

		Rule(
			@"^[ \t]*(?:(?:public|internal|private|protected|static|readonly|partial|unsafe|file|new)[ \t]+)*struct[ \t]+(?<name>\w+)",
			DocumentSymbolKind.Struct
		),

		Rule(
			@"^[ \t]*(?:(?:public|internal|private|protected|partial|unsafe|file|new)[ \t]+)*interface[ \t]+(?<name>\w+)",
			DocumentSymbolKind.Interface
		),

		Rule(@"^[ \t]*(?:(?:public|internal|private|protected|file|new)[ \t]+)*enum[ \t]+(?<name>\w+)", DocumentSymbolKind.Enum),

		Rule(
			@"^[ \t]*(?:(?:public|internal|private|protected|static|virtual|override|abstract|async|sealed|extern|unsafe|new|partial)[ \t]+)+[\w<>\[\],.?]+[ \t]+(?<name>\w+)[ \t]*\((?<detail>[^)]*)\)",
			DocumentSymbolKind.Method
		),
	];

	private static readonly RegexSymbolRule[] s_visualBasicSymbols =
	[
		Rule(
			@"^[ \t]*(?:(?:Public|Friend|Private|Protected|Partial)[ \t]+)*Module[ \t]+(?<name>\w+)",
			DocumentSymbolKind.Module,
			RegexOptions.IgnoreCase
		),

		Rule(
			@"^[ \t]*(?:(?:Public|Friend|Private|Protected|Partial|MustInherit|NotInheritable)[ \t]+)*Class[ \t]+(?<name>\w+)",
			DocumentSymbolKind.Class,
			RegexOptions.IgnoreCase
		),

		Rule(
			@"^[ \t]*(?:(?:Public|Friend|Private|Protected|Shared|Overrides|Overridable)[ \t]+)*(?:Function|Sub)[ \t]+(?<name>\w+)[ \t]*\((?<detail>[^)]*)\)",
			DocumentSymbolKind.Function,
			RegexOptions.IgnoreCase
		),
	];

	private static readonly RegexSymbolRule[] s_jsonSymbols = [Rule(@"^[ \t]*""(?<name>[^""\\\r\n]+)""[ \t]*:", DocumentSymbolKind.Key)];

	/// <summary>
	/// Creates the word completion of a language, which also offers the words of the other open documents of it.
	/// </summary>
	/// <param name="kind">The language of the document.</param>
	/// <param name="otherDocuments">Returns the texts of the open documents of the language.</param>
	internal static WordCompletionProvider CreateWordCompletion(SampleDocumentKind kind, Func<IReadOnlyList<string>> otherDocuments) =>
		new(CreateWordOptions(kind, otherDocuments));

	/// <summary>
	/// Creates the options of the word completion of a language, for a provider that adds words to a list of its own.
	/// </summary>
	internal static WordCompletionOptions CreateWordOptions(SampleDocumentKind kind, Func<IReadOnlyList<string>> otherDocuments) =>
		new() { WordPattern = WordPatternOf(kind), GetOtherDocumentTexts = otherDocuments };

	/// <summary>Creates the provider that marks the occurrences of the word at the caret.</summary>
	internal static IDocumentHighlightProvider CreateHighlights(SampleDocumentKind kind) =>
		new WordDocumentHighlightProvider(new WordDocumentHighlightOptions { WordPattern = WordPatternOf(kind) });

	/// <summary>
	/// Creates the provider that folds a document of a language by markers, brackets and indentation.
	/// </summary>
	internal static IFoldingRangeProvider CreateFolding(SampleDocumentKind kind) => new StructuralFoldingRangeProvider(FoldingOptionsOf(kind));

	/// <summary>
	/// Creates the outline of a language from regular expressions, or <see langword="null"/> for a language
	/// with no rules.
	/// </summary>
	internal static IDocumentSymbolProvider? CreateSymbols(SampleDocumentKind kind)
	{
		return kind switch
		{
			SampleDocumentKind.CSharp => new RegexDocumentSymbolProvider(s_cSharpSymbols, nestByIndentation: true),
			SampleDocumentKind.VisualBasic => new RegexDocumentSymbolProvider(s_visualBasicSymbols, nestByIndentation: true),
			SampleDocumentKind.Json => new RegexDocumentSymbolProvider(s_jsonSymbols, nestByIndentation: true),
			_ => null,
		};
	}

	// A language with a configuration file takes its word pattern from it, and the others use the letters, digits and underscores of an identifier.
	private static Regex? WordPatternOf(SampleDocumentKind kind) => SampleLanguages.Shared.ConfigurationOf(kind)?.WordPattern;

	private static StructuralFoldingOptions FoldingOptionsOf(SampleDocumentKind kind)
	{
		if (SampleLanguages.Shared.ConfigurationOf(kind) is { } configuration)
			return configuration.CreateFoldingOptions(TabSize);

		return kind switch
		{
			// A C# block ends at a closing brace, so the brackets fold it, and the regions fold by their markers.
			SampleDocumentKind.CSharp => new StructuralFoldingOptions
			{
				FoldByIndentation = false,
				BracketPairs = BracketOperations.StandardPairs,
				Comments = SampleEditingFeatures.CodeSyntaxOf(kind) ?? default,
				MarkerStart = Pattern(@"^[ \t]*#region\b"),
				MarkerEnd = Pattern(@"^[ \t]*#endregion\b"),
			},

			// A Visual Basic block ends at its End line, which the indentation shows, and the regions fold by their markers.
			SampleDocumentKind.VisualBasic => new StructuralFoldingOptions
			{
				TabSize = TabSize,
				MarkerStart = Pattern(@"^[ \t]*#Region\b", RegexOptions.IgnoreCase),
				MarkerEnd = Pattern(@"^[ \t]*#End[ \t]+Region\b", RegexOptions.IgnoreCase),
			},

			SampleDocumentKind.Json => new StructuralFoldingOptions
			{
				FoldByIndentation = false,
				BracketPairs = BracketOperations.StandardPairs,
				Comments = new CommentSyntax(null, null, StringLiteralStyles.DoubleQuoted),
			},

			_ => new StructuralFoldingOptions { TabSize = TabSize },
		};
	}

	private static RegexSymbolRule Rule(string pattern, DocumentSymbolKind kind, RegexOptions options = RegexOptions.None) =>
		new(Pattern(pattern, options | RegexOptions.Multiline), kind);

	private static Regex Pattern(string pattern, RegexOptions options = RegexOptions.None) =>
		new(pattern, options | RegexOptions.CultureInvariant, s_matchTimeout);
}
