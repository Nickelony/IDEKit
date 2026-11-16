using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// Lists the documentation runs that pass a length aim of AGENTS.md, and the text that still uses a term
/// the vocabulary replaces. It never fails.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RepositoryReport)]
public sealed partial class DocumentationReportTests
{
	public TestContext TestContext { get; set; } = null!;

	/// <summary>Reads the paragraph word aim from AGENTS.md.</summary>
	[GeneratedRegex(@"A paragraph\s+aims\s+for\s+at\s+most (?<limit>\d+) words", RegexOptions.CultureInvariant)]
	private static partial Regex ParagraphAim();

	/// <summary>Reads the list-item word aim from AGENTS.md.</summary>
	[GeneratedRegex(@"A\s+list\s+item\s+aims\s+for\s+at\s+most (?<limit>\d+) words", RegexOptions.CultureInvariant)]
	private static partial Regex ListItemAim();

	/// <summary>Reads the sentence length that is worth splitting from AGENTS.md.</summary>
	[GeneratedRegex(@"one\s+past (?<limit>\d+) is worth splitting", RegexOptions.CultureInvariant)]
	private static partial Regex SentenceAim();

	/// <summary>Reads the summary word aim from AGENTS.md.</summary>
	[GeneratedRegex(@"`<summary>` aims for\s+one sentence of at most (?<limit>\d+) words", RegexOptions.CultureInvariant)]
	private static partial Regex SummaryAim();

	/// <summary>Reads the word aim of a parameter, a return value and an exception from AGENTS.md.</summary>
	[GeneratedRegex(@"`<exception>` aims for\s+at most (?<limit>\d+) words", RegexOptions.CultureInvariant)]
	private static partial Regex PartAim();

	/// <summary>Reads the remarks word aim from AGENTS.md.</summary>
	[GeneratedRegex(@"`<remarks>` aims for\s+at most (?<limit>\d+) words", RegexOptions.CultureInvariant)]
	private static partial Regex RemarksAim();

	/// <summary>Reads the inline comment run word aim from AGENTS.md.</summary>
	[GeneratedRegex(@"inline comment run aims for\s+at most (?<limit>\d+) words", RegexOptions.CultureInvariant)]
	private static partial Regex InlineCommentAim();

	/// <summary>Reads the page word aim from AGENTS.md.</summary>
	[GeneratedRegex(@"A page under `docs/` aims\s+for at most (?<limit>\d+) words", RegexOptions.CultureInvariant)]
	private static partial Regex PageAim();

	/// <summary>Reads the package readme word aim from AGENTS.md.</summary>
	[GeneratedRegex(@"a package readme\s+for at most (?<limit>\d+)", RegexOptions.CultureInvariant)]
	private static partial Regex ReadmeAim();

	[TestMethod]
	public void ReportsRunsPastTheAims()
	{
		// The aims are guidance. A protocol term can keep a run past them, so the report lists the runs and
		// the run never fails. Read it with detailed verbosity.
		List<string> paragraphs = DocumentationModel.ParagraphAndListItemRunsPastAim(
			paragraphAim: ShapeAim(ParagraphAim(), "paragraph"),
			itemAim: ShapeAim(ListItemAim(), "list item")
		);

		List<string> sentences = DocumentationModel.SentencesPastAim(ShapeAim(SentenceAim(), "sentence"));

		List<string> summaries = DocumentationModel.DocElementsPastAim(["summary"], ShapeAim(SummaryAim(), "summary"), sentenceAim: 1);

		List<string> parts = DocumentationModel.DocElementsPastAim(
			["param", "returns", "exception"],
			ShapeAim(PartAim(), "param, returns and exception")
		);

		List<string> remarks = DocumentationModel.DocElementsPastAim(["remarks"], ShapeAim(RemarksAim(), "remarks"));

		List<string> comments = DocumentationModel.InlineCommentRunsPastAim(ShapeAim(InlineCommentAim(), "inline comment run"));
		List<string> pages = DocumentationModel.PagesPastAim(ShapeAim(PageAim(), "page"), ShapeAim(ReadmeAim(), "package readme"));

		Report("Paragraphs and list items past an aim", paragraphs);
		Report("Sentences past an aim", sentences);
		Report("Summaries past an aim", summaries);
		Report("Parameters, return values and exceptions past an aim", parts);
		Report("Remarks past an aim", remarks);
		Report("Inline comment runs past an aim", comments);
		Report("Pages and package readmes past an aim", pages);
	}

	[TestMethod]
	public void ReportsTheTermsThatTheVocabularyReplaces()
	{
		// The terms are a guard once the doc pass has replaced them: moving a term into BannedPhrases.Shared() makes
		// DocumentationGuardTests fail on it.
		List<string> terms = DocumentationModel.PhraseViolations(BannedPhrases.Terms(), BannedPhrases.Terms());
		Report("Terms that the vocabulary replaces", terms);
	}

	private void Report(string title, List<string> runs)
	{
		TestContext.WriteLine($"{title}: {runs.Count}");

		foreach (string run in runs)
			TestContext.WriteLine(run);
	}

	private static int ShapeAim(Regex pattern, string name)
	{
		Match match = pattern.Match(File.ReadAllText(RepositoryPaths.Below("AGENTS.md")));

		Assert.IsTrue(match.Success, $"AGENTS.md does not state the {name} aim.");

		return int.Parse(match.Groups["limit"].Value, CultureInfo.InvariantCulture);
	}
}
