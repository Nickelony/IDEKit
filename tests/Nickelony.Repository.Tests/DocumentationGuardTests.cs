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

	private static string FailMessage(string subject, List<string> violations, string fix)
	{
		return $"{subject} violate the documentation rules of AGENTS.md:"
			+ Environment.NewLine
			+ string.Join(Environment.NewLine, violations)
			+ Environment.NewLine
			+ fix;
	}
}
