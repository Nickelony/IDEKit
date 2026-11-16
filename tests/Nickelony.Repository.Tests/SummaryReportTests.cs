using System;
using System.Collections.Generic;
using System.IO;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// Lists the summaries of the library source that a reviewer should sharpen: those that repeat the name,
/// and those that open as the signature does. It never fails.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RepositoryReport)]
public sealed class SummaryReportTests
{
	public TestContext TestContext { get; set; } = null!;

	[TestMethod]
	public void ReportsSummariesThatRestateTheName()
	{
		// A restatement is a defect that a word list cannot rule out without false hits, so the report lists the candidates and a review decides.
		Report("Summaries that restate the name of their member", DocumentComments.RestatedSummaries);
	}

	[TestMethod]
	public void ReportsSummariesThatOpenAsTheSignatureDoes()
	{
		// The openings become a guard once the doc pass has rewritten them: this method moves into DocumentCommentGuardTests with an assertion
		// that the list is empty.
		Report("Summaries that open with an accessor word or with a constructor phrase", DocumentComments.SummaryOpeningViolations);
	}

	private void Report(string title, Func<string, List<string>> find)
	{
		List<string> hits = [];

		foreach (string file in DocumentationModel.LibrarySourceFiles())
		{
			foreach (string hit in find(File.ReadAllText(file)))
				hits.Add($"{DocumentationModel.RepoPath(file)}:{hit}");
		}

		TestContext.WriteLine($"{title}: {hits.Count}");

		foreach (string hit in hits)
			TestContext.WriteLine(hit);
	}
}
