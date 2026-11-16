using System;
using System.Collections.Generic;
using System.IO;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The markup and the openings of the <c>///</c> comments of the library source, as the documentation rules
/// of AGENTS.md set them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class DocumentCommentGuardTests
{
	[TestMethod]
	public void ADocCommentUsesOnlyMarkupThatRenders()
	{
		List<string> violations = [];

		foreach (string file in DocumentationModel.LibrarySourceFiles())
		{
			foreach (string violation in DocumentComments.MarkupViolations(File.ReadAllText(file)))
				violations.Add($"{DocumentationModel.RepoPath(file)}:{violation}");
		}

		Assert.IsEmpty(
			violations,

			"A /// comment uses <see>, <c>, <para> and a typed <list> of <item><description>, because the editor shows Markdown syntax as raw marks"
				+ " and the site drops an untyped list:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
		);
	}

	[TestMethod]
	public void ADocCommentKeepsEachListAndParagraphInsideAnElement()
	{
		List<string> violations = [];

		foreach (string file in DocumentationModel.LibrarySourceFiles())
		{
			foreach (string violation in DocumentComments.UnwrappedBlocks(File.ReadAllText(file)))
				violations.Add($"{DocumentationModel.RepoPath(file)}:{violation}");
		}

		Assert.IsEmpty(
			violations,

			"A <list> or <para> of a /// comment sits inside <remarks>, <summary> or another element, because the editor and the site read only the known"
				+ " elements and drop a run beside them:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
		);
	}
}
