using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Nickelony.Repository.Tests;

/// <summary>
/// Reads the XML doc comments of a C# source text: the elements a member documents, how long each is, and which markup
/// it uses.
/// </summary>
/// <remarks>
/// Each method takes the text of one file, so a test can pin a bad case and an honest case without a file on disk.
/// </remarks>
internal static partial class DocumentComments
{
	/// <summary>The elements whose text is code, which no markup rule reads as prose.</summary>
	private static readonly string[] s_codeElements = ["c", "code"];

	/// <summary>The elements that start a block of their own, so the words around them do not run together.</summary>
	private static readonly string[] s_blockElements = ["para", "list", "item", "description", "term", "listheader", "example", "code"];

	/// <summary>The words that carry no fact of a member, which a restatement of the name may use freely.</summary>
	private static readonly HashSet<string> s_stopWords =
	[
		.. new[]
		{
			"the",
			"a",
			"an",
			"of",
			"whether",
			"gets",
			"sets",
			"value",
			"indicates",
			"to",
			"for",
			"is",
			"are",
			"in",
			"by",
			"with",
			"and",
			"or",
			"this",
			"that",
			"returns",
			"creates",
			"specified",
		}.Select(Stem),
	];

	/// <summary>
	/// A sentence ends at a mark that whitespace and a capital letter follow, so "e.g. a file" stays whole.
	/// </summary>
	[GeneratedRegex(@"(?<=[.!?])\s+(?=[A-Z])", RegexOptions.CultureInvariant)]
	private static partial Regex SentenceEnd();

	/// <summary>
	/// A backtick, a bold or italic pair, a link or a heading marker: Markdown that the editor shows as raw marks.
	/// </summary>
	[GeneratedRegex(@"`|\*\*|(?<!\w)__\w|\[[^\]\r\n]+\]\([^)\r\n]+\)", RegexOptions.CultureInvariant)]
	private static partial Regex MarkdownSyntax();

	/// <summary>A line that opens on a heading or a list bullet, which is Markdown.</summary>
	[GeneratedRegex(@"^\s*(?:#{1,6}\s|[-*+]\s)", RegexOptions.CultureInvariant)]
	private static partial Regex MarkdownLineStart();

	/// <summary>A property summary that opens as an accessor, which the signature already shows.</summary>
	[GeneratedRegex(@"^\s*(?:Gets or sets|Gets|Indicates whether)\b", RegexOptions.CultureInvariant)]
	private static partial Regex AccessorOpening();

	[GeneratedRegex(@"^\s*Initializes a new instance\b", RegexOptions.CultureInvariant)]
	private static partial Regex InitializesOpening();

	/// <summary>The boundary between the words of a PascalCase name.</summary>
	[GeneratedRegex(@"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", RegexOptions.CultureInvariant)]
	private static partial Regex NameWordBoundary();

	[GeneratedRegex(@"[A-Za-z]+", RegexOptions.CultureInvariant)]
	private static partial Regex Letters();

	/// <summary>One doc element: its name, its first line, and the length of its prose.</summary>
	/// <param name="Name">The element name, such as <c>summary</c>.</param>
	/// <param name="Line">The line the element opens on, counted from 1.</param>
	/// <param name="Words">The words of its prose, where a <c>see</c> or <c>paramref</c> tag counts as one.</param>
	/// <param name="Sentences">The sentences of its prose.</param>
	internal sealed record DocElement(string Name, int Line, int Words, int Sentences);

	/// <summary>Reads the length of each documented element of a source text.</summary>
	internal static IReadOnlyList<DocElement> Elements(string text)
	{
		List<DocElement> elements = [];

		foreach (DocumentationCommentTriviaSyntax comment in Comments(Root(text)))
		{
			foreach (XmlElementSyntax element in comment.Content.OfType<XmlElementSyntax>())
			{
				string prose = Prose(element);
				elements.Add(new(Name: ElementName(element), Line: Line(element), Words: WordCount(prose), Sentences: SentenceCount(prose)));
			}
		}

		return elements;
	}

	/// <summary>
	/// Finds the markup that a <c>///</c> comment may not use: Markdown syntax, <c>b</c>, <c>i</c> and <c>br</c>,
	/// a list with no type, and an item with loose text.
	/// </summary>
	internal static List<string> MarkupViolations(string text)
	{
		List<string> violations = [];

		foreach (DocumentationCommentTriviaSyntax comment in Comments(Root(text)))
		{
			foreach (SyntaxNode node in comment.DescendantNodes())
			{
				switch (node)
				{
					case XmlEmptyElementSyntax { Name: var empty } when IsAny(empty.ToString(), "br", "b", "i"):
						violations.Add($"{Line(node)}: <{empty}/> is not markup that the editor and the site both render");
						break;

					case XmlElementSyntax element:
						string name = ElementName(element);

						if (IsAny(name, "b", "i", "br"))
							violations.Add($"{Line(node)}: <{name}> is not markup that the editor and the site both render");

						if (
							name == "list"
							&& !element.StartTag.Attributes.OfType<XmlAttributeSyntax>().Any(attribute => attribute.Name.ToString() == "type")
						)
						{
							violations.Add($"{Line(node)}: <list> has no type, so the site drops its items");
						}

						if (name == "item" && !IsWrapped(element))
							violations.Add($"{Line(node)}: <item> holds text outside <description>, which the site drops");

						break;

					case XmlTextSyntax run when !IsInCode(run):
						foreach (SyntaxToken token in run.TextTokens.Where(token => token.IsKind(SyntaxKind.XmlTextLiteralToken)))
						{
							if (MarkdownSyntax().IsMatch(token.Text))
								violations.Add($"{Line(token)}: Markdown syntax outside <c> in \"{token.Text.Trim()}\"");
							else if (StartsLine(token) && MarkdownLineStart().IsMatch(token.Text))
								violations.Add($"{Line(token)}: Markdown list or heading in \"{token.Text.Trim()}\"");
						}

						break;
				}
			}
		}

		return violations;
	}

	/// <summary>
	/// Finds the <c>para</c> and <c>list</c> elements that sit directly in a <c>///</c> comment, outside the
	/// <c>remarks</c> or another element that holds them, because the editor and the site read only the known elements.
	/// </summary>
	internal static List<string> UnwrappedBlocks(string text)
	{
		List<string> violations = [];

		foreach (DocumentationCommentTriviaSyntax comment in Comments(Root(text)))
		{
			foreach (XmlElementSyntax element in comment.Content.OfType<XmlElementSyntax>())
			{
				string name = ElementName(element);

				if (IsAny(name, "para", "list"))
					violations.Add($"{Line(element)}: <{name}> sits outside <remarks> or another element that holds it");
			}
		}

		return violations;
	}

	/// <summary>
	/// Finds the summaries that open as the signature already does: an accessor property that gets, or a constructor
	/// that initializes an instance.
	/// </summary>
	internal static List<string> SummaryOpeningViolations(string text)
	{
		List<string> violations = [];

		foreach (MemberDeclarationSyntax member in Root(text).DescendantNodes().OfType<MemberDeclarationSyntax>())
		{
			(string Prose, int Line)? summary = SummaryOf(member);

			if (summary is not { } found)
				continue;

			if (member is PropertyDeclarationSyntax property && AccessorOpening().IsMatch(found.Prose))
				violations.Add($"{found.Line}: property {property.Identifier.Text} opens with an accessor word: \"{Preview(found.Prose)}\"");

			if (member is ConstructorDeclarationSyntax constructor && InitializesOpening().IsMatch(found.Prose))
				violations.Add($"{found.Line}: constructor {constructor.Identifier.Text} opens with \"Initializes a new instance\"");
		}

		return violations;
	}

	/// <summary>
	/// Finds the public and protected members whose summary says nothing that the split name does not.
	/// </summary>
	internal static List<string> RestatedSummaries(string text)
	{
		List<string> violations = [];

		foreach (SyntaxNode member in Root(text).DescendantNodes().Where(IsDocumentedKind))
		{
			if (!IsExposed(member) || NameOf(member) is not { Length: > 0 } name)
				continue;

			(string Prose, int Line)? summary = SummaryOf(member);

			if (summary is not { } found)
				continue;

			HashSet<string> nameWords = [.. NameWordBoundary().Split(name).Select(Stem)];

			string[] content = [.. Letters().Matches(found.Prose).Select(match => Stem(match.Value)).Where(word => !s_stopWords.Contains(word))];

			if (content.All(nameWords.Contains))
				violations.Add($"{found.Line}: {name}: \"{Preview(found.Prose)}\"");
		}

		return violations;
	}

	private static bool IsDocumentedKind(SyntaxNode node)
	{
		return node
			is BaseMethodDeclarationSyntax
				or BasePropertyDeclarationSyntax
				or BaseFieldDeclarationSyntax
				or EnumMemberDeclarationSyntax
				or BaseTypeDeclarationSyntax
				or DelegateDeclarationSyntax;
	}

	// A member that a NuGet reader sees: it is public or protected, or it belongs to an interface.
	private static bool IsExposed(SyntaxNode member)
	{
		if (member is EnumMemberDeclarationSyntax)
			return member.Parent is BaseTypeDeclarationSyntax { Modifiers: var enumModifiers } && IsPublic(enumModifiers);

		if (member.Parent is InterfaceDeclarationSyntax)
			return true;

		SyntaxTokenList modifiers = member switch
		{
			MemberDeclarationSyntax declaration => declaration.Modifiers,
			_ => default,
		};

		return IsPublic(modifiers);
	}

	private static bool IsPublic(SyntaxTokenList modifiers) =>
		modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword) || modifier.IsKind(SyntaxKind.ProtectedKeyword));

	private static string? NameOf(SyntaxNode member)
	{
		return member switch
		{
			BaseTypeDeclarationSyntax type => type.Identifier.Text,
			MethodDeclarationSyntax method => method.Identifier.Text,
			PropertyDeclarationSyntax property => property.Identifier.Text,
			EventDeclarationSyntax declared => declared.Identifier.Text,
			BaseFieldDeclarationSyntax field => field.Declaration.Variables.FirstOrDefault()?.Identifier.Text,
			EnumMemberDeclarationSyntax enumMember => enumMember.Identifier.Text,
			DelegateDeclarationSyntax delegateDeclaration => delegateDeclaration.Identifier.Text,
			_ => null,
		};
	}

	// A word, lowercase, without its plural: "pairs" and "pair" are one word, and so are "entries" and "entry".
	private static string Stem(string word)
	{
		string lower = word.ToLowerInvariant();

		if (lower.EndsWith("ies", StringComparison.Ordinal) && lower.Length > 4)
			return string.Concat(lower.AsSpan(0, lower.Length - 3), "y");

		return lower.EndsWith('s') && !lower.EndsWith("ss", StringComparison.Ordinal) && lower.Length > 3 ? lower[..^1] : lower;
	}

	private static (string Prose, int Line)? SummaryOf(SyntaxNode member)
	{
		DocumentationCommentTriviaSyntax? comment = member
			.GetLeadingTrivia()
			.Select(trivia => trivia.GetStructure())
			.OfType<DocumentationCommentTriviaSyntax>()
			.LastOrDefault();

		XmlElementSyntax? summary = comment?.Content.OfType<XmlElementSyntax>().FirstOrDefault(element => ElementName(element) == "summary");

		return summary is null ? null : (Prose(summary).Trim(), Line(summary));
	}

	private static SyntaxNode Root(string text) =>
		CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse)).GetRoot();

	private static IEnumerable<DocumentationCommentTriviaSyntax> Comments(SyntaxNode root)
	{
		return root.DescendantTrivia()
			.Where(trivia => trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia))
			.Select(trivia => trivia.GetStructure())
			.OfType<DocumentationCommentTriviaSyntax>();
	}

	private static string ElementName(XmlElementSyntax element) => element.StartTag.Name.ToString();

	private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

	private static int Line(SyntaxToken token) => token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

	private static bool IsAny(string name, params string[] names) => names.Contains(name, StringComparer.Ordinal);

	private static bool IsInCode(XmlTextSyntax run) =>
		run.Ancestors().OfType<XmlElementSyntax>().Any(element => IsAny(ElementName(element), s_codeElements));

	// A token starts its line when the token before it ends one: the tag of the element that opens the block is not a line start.
	private static bool StartsLine(SyntaxToken token) => token.GetPreviousToken(includeZeroWidth: true).IsKind(SyntaxKind.XmlTextLiteralNewLineToken);

	// An item wraps its text in a description when it holds one and holds no other text of its own.
	private static bool IsWrapped(XmlElementSyntax item)
	{
		bool hasDescription = item.Content.OfType<XmlElementSyntax>().Any(child => ElementName(child) == "description");

		bool hasLooseText = item.Content.OfType<XmlTextSyntax>().Any(run => run.TextTokens.Any(token => token.Text.Trim().Length > 0));

		bool hasLooseTag = item.Content.OfType<XmlEmptyElementSyntax>().Any();

		return hasDescription && !hasLooseText && !hasLooseTag;
	}

	// The prose of an element as a reader counts it: a tag that names code stands for one word, and the text of its children follows.
	private static string Prose(SyntaxNode node)
	{
		switch (node)
		{
			case XmlTextSyntax run:
				return string.Concat(run.TextTokens.Select(token => token.IsKind(SyntaxKind.XmlTextLiteralNewLineToken) ? " " : token.Text));

			case XmlElementSyntax element:
				string inner = string.Concat(element.Content.Select(Prose));
				return IsAny(ElementName(element), s_blockElements) ? $" {inner} " : inner;

			case XmlEmptyElementSyntax:
				return "code";

			default:
				return string.Empty;
		}
	}

	private static int WordCount(string prose) =>
		prose.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(word => word.Any(char.IsLetterOrDigit));

	private static int SentenceCount(string prose) => SentenceEnd().Split(prose.Trim()).Count(sentence => sentence.Trim().Length > 0);

	private static string Preview(string prose) => string.Join(" ", prose.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(8));
}
