using System;
using System.Collections.Generic;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>The documentation rules of AGENTS.md that no compiler enforces.</summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class DocumentationGuardTests
{
	[TestMethod]
	public void NoBannedPhrases()
	{
		List<string> violations = DocumentationModel.PhraseViolations(BannedPhrases.Page(), BannedPhrases.Comment());
		Assert.IsEmpty(violations, FailMessage("Banned phrases", violations, "Remove the phrase, or reword the sentence without it."));
	}

	[TestMethod]
	public void NoBritishSpellings()
	{
		List<string> violations = DocumentationModel.SpellingViolations(BannedPhrases.BritishSpelling());
		Assert.IsEmpty(violations, FailMessage("British spellings", violations, "Write the US spelling."));
	}

	[TestMethod]
	public void NoFileNamesTheReviewFindings()
	{
		const string record = "REVIEW_FINDINGS";

		AllowList allowed = new(
			"review findings references",
			("AGENTS.md", "The rule that makes the record the one file that keeps history names it."),
			("tests/Nickelony.Repository.Tests/DocumentationGuardTests.cs", "The guard names the record it protects.")
		);

		List<string> violations = [];

		foreach (string path in DocumentationModel.FilesContaining(record, exceptFile: record + ".md"))
		{
			if (!allowed.Allows(path))
				violations.Add(allowed.Rejection($"{path} names {record}, which belongs to the owner and stays out of every other file.", nameof(DocumentationGuardTests)));
		}

		violations.AddRange(allowed.UnmatchedMessages(nameof(DocumentationGuardTests)));

		Assert.IsEmpty(violations, FailMessage("References to the review findings", violations, "Remove the mention."));
	}

	private static string FailMessage(string subject, List<string> violations, string fix)
	{
		return $"{subject} violate the documentation rules of AGENTS.md:"
			+ Environment.NewLine
			+ string.Join(Environment.NewLine, violations)
			+ Environment.NewLine
			+ fix;
	}
}
