using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The phrases that the documentation rules of AGENTS.md ban, as patterns that one guard applies to the pages
/// and to the comments.
/// </summary>
/// <remarks>
/// A pattern bans the sense that a rule names and lets the honest sense through: the participle after "previously"
/// names runtime state, and "just before" is a timing. <c>DocumentationPatternTests</c> pins one bad case
/// and one honest case for each narrowed pattern.
/// </remarks>
internal static partial class BannedPhrases
{
	private const string SecondPersonName = "second person";

	private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

	/// <summary>
	/// A participle after the word names runtime state ("the previously focused tab"); anything else is history.
	/// </summary>
	[GeneratedRegex(@"\bpreviously\b(?!\s+\w+ed\b)", Options)]
	private static partial Regex Previously();

	/// <summary>
	/// Bans the word before a change verb; a document that is no longer open describes runtime state.
	/// </summary>
	[GeneratedRegex(@"\bno longer\s+(?:supported|needed|required|used\s+by|exists?)\b", Options)]
	private static partial Regex NoLonger();

	[GeneratedRegex(@"\bwe decided\b", Options)]
	private static partial Regex WeDecided();

	/// <summary>Bans the history of a code element; a document, a file or a tab is renamed at run time.</summary>
	[GeneratedRegex(
		@"\b(?:types?|members?|methods?|propert(?:y|ies)|class(?:es)?|packages?|namespaces?|options?|parameters?)(?:\s+(?:`[^`]*`|<c>[^<]*</c>|<see\s[^>]*/>))?\s+(?:was|were|has been|have been) renamed\b",
		Options
	)]
	private static partial Regex WasRenamed();

	[GeneratedRegex(@"\blegacy\b", Options)]
	private static partial Regex Legacy();

	[GeneratedRegex(@"\bmigrated\b", Options)]
	private static partial Regex Migrated();

	/// <summary>Bans a switch verb before on or off, not the keyword noun.</summary>
	[GeneratedRegex(
		@"\bswitch(?:es|ed|ing)\b(?:[\s-]+\S+){0,3}?[\s-]+(?:on|off)\b"
			+ @"|\bswitch(?:es|ed|ing)?\s+(?:on|off)\b"
			+ @"|\bswitch\s+(?:the|this|these|those|it|them|its|their)\b(?:[\s-]+\S+){0,3}?[\s-]+(?:on|off)\b",
		Options
	)]
	private static partial Regex SwitchOnOrOff();

	/// <summary>Allowed after a comma, a semicolon or an auxiliary verb.</summary>
	[GeneratedRegex(@"(?<![,;]\s)(?<!\b(?:is|are|was|were|be|been|being)\s)\bused to\b", Options)]
	private static partial Regex UsedTo();

	[GeneratedRegex(@"\bnote that\b", Options)]
	private static partial Regex NoteThat();

	[GeneratedRegex(@"\bkeep in mind\b", Options)]
	private static partial Regex KeepInMind();

	/// <summary>Bans "it is worth" plus a noting or saying verb; "worth doing" passes.</summary>
	[GeneratedRegex(@"\bit is worth (?:noting|mentioning|saying|stating)\b", Options)]
	private static partial Regex ItIsWorth();

	[GeneratedRegex(@"\bin other words\b", Options)]
	private static partial Regex InOtherWords();

	/// <summary>
	/// A claim that the rules of the repository are complete, which ages on the next rule. A TextMate or ignore rule
	/// is not one.
	/// </summary>
	[GeneratedRegex(@"\bevery rule\b", Options)]
	private static partial Regex EveryRule();

	[GeneratedRegex(@"\ball rules\b", Options)]
	private static partial Regex AllRules();

	[GeneratedRegex(@"\bthe following rules\b", Options)]
	private static partial Regex TheFollowingRules();

	/// <summary>
	/// A census of a family that grows, where the noun names the family; "all three" of a type's fixed members passes.
	/// </summary>
	[GeneratedRegex(
		@"\ball (?:two|three|four|five) (?:readmes?|packages?|products?|providers?|projects?|bindings?|engines?|adapters?|heads?|engine halves|families)\b",
		Options
	)]
	private static partial Regex AllFamily();

	/// <summary>
	/// A census of a family that grows, where the noun names the family; "both keys" of a type's fixed pair passes.
	/// </summary>
	[GeneratedRegex(
		@"\bboth (?:readmes?|packages?|products?|providers?|projects?|bindings?|engines?|adapters?|heads?|engine halves|families)\b",
		Options
	)]
	private static partial Regex BothFamily();

	/// <summary>
	/// A census of a family that grows, where the noun names the family; "the two keys" or "the three options"
	/// of a type pass.
	/// </summary>
	[GeneratedRegex(
		@"\bthe (?:two|three|four|five) (?:rules?|packages?|products?|providers?|projects?|tiers?|bindings?|engines?|adapters?|heads?|engine halves|families)\b",
		Options
	)]
	private static partial Regex TheCountedFamily();

	[GeneratedRegex(@"\bsimply\b", Options)]
	private static partial Regex Simply();

	[GeneratedRegex(@"\bbasically\b", Options)]
	private static partial Regex Basically();

	/// <summary>
	/// Filler before a verb; a timing or a measure ("just before", "just enough") and the contrast "not just" pass.
	/// </summary>
	[GeneratedRegex(@"(?<!\bnot\s)\bjust\b(?!\s+(?:before|after|as|once|enough|right)\b)", Options)]
	private static partial Regex Just();

	[GeneratedRegex(@"\bin order to\b", Options)]
	private static partial Regex InOrderTo();

	[GeneratedRegex(@"\bthe fact that\b", Options)]
	private static partial Regex TheFactThat();

	[GeneratedRegex(@"\b(?:is|are) able to\b", Options)]
	private static partial Regex IsAbleTo();

	[GeneratedRegex(@"\bit(?:'s| is) important to note\b", Options)]
	private static partial Regex ItIsImportantToNote();

	/// <summary>The reader addressed directly, which a page may do and a comment may not.</summary>
	[GeneratedRegex(@"\b(?:you|your|yours)\b", Options)]
	private static partial Regex SecondPerson();

	/// <summary>A dash other than the hyphen-minus, which the repository never uses.</summary>
	[GeneratedRegex(@"[\p{Pd}-[\-]]", RegexOptions.CultureInvariant)]
	private static partial Regex TypographicDash();

	/// <summary>The words "the user" replace, so one word names the one at the keyboard.</summary>
	[GeneratedRegex(@"\b(?:a|the) person\b", Options)]
	private static partial Regex APerson();

	[GeneratedRegex(
		@"\b(?:un|re|non|pre|post|dis|mis|over|under|co|de|sub|inter|anti|semi|multi|bi|tri|auto|super|out|mid)?(?:(?:acknowledgement|ageing|aluminium|apologis|armour|authoris|behaviour|catalogue|categoris|colour"
			+ @"|criticis|customis|defence|endeavour|equalis|favour|finalis|flavour|generalis|grey|harbour|honour"
			+ @"|humour|initialis|instalment|itemis|judgement|labell|labour|licence|litre|localis|manoeuvr|marshall|maximis"
			+ @"|memoris|minimis|modell(?:ed|ing|ers?)|moustache|neighbour|normalis|odour|offence|parlour|plough"
			+ @"|practis|pretence|prioritis|recognis|rigour|rumour|saviour|sceptic|serialis|sizeable|skilful"
			+ @"|splendour|stabilis|standardis|summaris|synchronis|tumour|utilis|valour|vapour|visualis|wilful|whilst"
			+ @"|amongst|behove|cheque|enquir|jewellery|kerb|mould|storey|tyre)\w*"
			+ @"|\w+isations?|cancell(?:ed|ing)|analys(?:e|ed|ing|ers?)|centr(?:e|es|ed)"
			+ @"|characteris(?:e|ed|es|ing)|emphasis(?:e|ed|es|ing)|dreamt|enrol|fulfil|learnt|leant|spelt"
			+ @"|optimis(?:e|ed|es|ing)|organis(?:e|ed|es|ing)|programmes?|realis(?:e|ed|es|ing)"
			+ @"|specialis(?:e|ed|es|ing)|full[\s-]+stop)\b",
		Options
	)]
	internal static partial Regex BritishSpelling();

	/// <summary>The phrases that a page and a comment both may not use.</summary>
	internal static (string Name, Regex Pattern)[] Shared()
	{
		return
		[
			("previously", Previously()),
			("no longer", NoLonger()),
			("we decided", WeDecided()),
			("was renamed", WasRenamed()),
			("legacy", Legacy()),
			("migrated", Migrated()),
			("used to", UsedTo()),
			("note that", NoteThat()),
			("keep in mind", KeepInMind()),
			("it is worth", ItIsWorth()),
			("in other words", InOtherWords()),
			("all of a family", AllFamily()),
			("both of a family", BothFamily()),
			("a set census", TheCountedFamily()),
			("simply", Simply()),
			("basically", Basically()),
			("just", Just()),
			("in order to", InOrderTo()),
			("the fact that", TheFactThat()),
			("is able to", IsAbleTo()),
			("switch on or off", SwitchOnOrOff()),
			("it's important to note", ItIsImportantToNote()),
			("typographic dash", TypographicDash()),
		];
	}

	/// <summary>
	/// The phrases of a page only: a census of the rules of this repository ages a page, while a comment
	/// about a TextMate rule or an ignore rule states a fact of the grammar or the file.
	/// </summary>
	internal static (string Name, Regex Pattern)[] PagesOnly() =>
		[("every rule", EveryRule()), ("all rules", AllRules()), ("the following rules", TheFollowingRules())];

	/// <summary>
	/// The phrases of a comment only: a comment never addresses its reader, and a page may say
	/// "you" where the imperative does not fit.
	/// </summary>
	internal static (string Name, Regex Pattern)[] CommentsOnly() => [(SecondPersonName, SecondPerson())];

	/// <summary>
	/// The terms that the vocabulary of a doc replaces, which a report lists until the doc pass has replaced
	/// each of them.
	/// </summary>
	internal static (string Name, Regex Pattern)[] Terms() => [("a person", APerson())];

	/// <summary>The phrases that a page may not use.</summary>
	internal static (string Name, Regex Pattern)[] Page() => [.. Shared(), .. PagesOnly()];

	/// <summary>The phrases that a comment may not use.</summary>
	internal static (string Name, Regex Pattern)[] Comment() => [.. Shared(), .. CommentsOnly()];

	/// <summary>Finds the pattern of a phrase by the name that a violation reports.</summary>
	internal static Regex Named(string name) =>
		Page().Concat(Comment()).Concat(Terms()).First(phrase => string.Equals(phrase.Name, name, StringComparison.Ordinal)).Pattern;
}
