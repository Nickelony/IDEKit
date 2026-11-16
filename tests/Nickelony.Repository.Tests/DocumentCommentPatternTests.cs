using System.Collections.Generic;
using System.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// Pins what the readers of <c>///</c> comments catch and what they let through, so a rule of the markup
/// or the openings keeps its honest cases.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class DocumentCommentPatternTests
{
	[TestMethod]
	public void ElementsCountWordsAndSentences()
	{
		const string Source = """
			public sealed class Sample
			{
				/// <summary>Scores a candidate by its <see cref="Label"/> and its <c>description</c>. A second sentence follows.</summary>
				/// <remarks>
				/// <para>One fact.</para>
				/// <list type="bullet">
				/// <item><description>Two more words.</description></item>
				/// </list>
				/// </remarks>
				public int Score(string label) => 0;
			}
			""";

		IReadOnlyList<DocumentComments.DocElement> elements = DocumentComments.Elements(Source);

		DocumentComments.DocElement summary = elements.Single(element => element.Name == "summary");
		DocumentComments.DocElement remarks = elements.Single(element => element.Name == "remarks");

		Assert.AreEqual(3, summary.Line);
		Assert.AreEqual(13, summary.Words);
		Assert.AreEqual(2, summary.Sentences);
		Assert.AreEqual(5, remarks.Words);
		Assert.AreEqual(2, remarks.Sentences);
	}

	[TestMethod]
	[DataRow("/// <summary>Shows the `name` of the item.</summary>")]
	[DataRow("/// <summary>Shows the **name** of the item.</summary>")]
	[DataRow("/// <summary>Shows the [name](https://example.com) of the item.</summary>")]
	[DataRow("/// <summary>Shows the <b>name</b> of the item.</summary>")]
	[DataRow("/// <summary>Shows the <i>name</i> of the item.</summary>")]
	[DataRow("/// <summary>Shows the name.<br/>Then the type.</summary>")]
	[DataRow("/// <remarks>\n/// - the first fact\n/// </remarks>")]
	[DataRow("/// <remarks>\n/// # A heading\n/// </remarks>")]
	[DataRow("/// <remarks>\n/// <list>\n/// <item><description>A fact.</description></item>\n/// </list>\n/// </remarks>")]
	[DataRow("/// <remarks>\n/// <list type=\"bullet\">\n/// <item>A fact.</item>\n/// </list>\n/// </remarks>")]
	[DataRow("/// <remarks>\n/// <list type=\"bullet\">\n/// <item><see cref=\"Sample\"/> when it ends.</item>\n/// </list>\n/// </remarks>")]
	public void MarkupBansWhatTheEditorOrTheSiteDoesNotRender(string comment) =>
		Assert.IsNotEmpty(DocumentComments.MarkupViolations(Declare(comment)), $"The markup guard should ban:{System.Environment.NewLine}{comment}");

	[TestMethod]
	[DataRow("/// <summary>Shows the <c>`name`</c> of the item, or <c>**</c> for a glob.</summary>")]
	[DataRow("/// <summary>Shows the <see cref=\"Sample\"/> of the item - a dash with spaces inside a sentence.</summary>")]
	[DataRow("/// <example>\n/// <code>\n/// var text = `raw`;\n/// </code>\n/// </example>")]
	[DataRow("/// <remarks>\n/// <list type=\"bullet\">\n/// <item><description>A fact.</description></item>\n/// </list>\n/// </remarks>")]
	[DataRow(
		"/// <remarks>\n/// <list type=\"number\">\n/// <item>\n/// <description>A step, <see cref=\"Sample\"/>.</description>\n/// </item>\n/// </list>\n/// </remarks>"
	)]
	[DataRow(
		"/// <remarks>\n/// <list type=\"table\">\n/// <listheader><term>Key</term><description>Effect</description></listheader>\n/// <item><term>A</term><description>B</description></item>\n/// </list>\n/// </remarks>"
	)]
	public void MarkupLetsTheRenderedFormsThrough(string comment) =>
		Assert.IsEmpty(DocumentComments.MarkupViolations(Declare(comment)), $"The markup guard should allow:{System.Environment.NewLine}{comment}");

	[TestMethod]
	[DataRow("/// <summary>Gets the name of the item.</summary>\npublic string Name { get; }")]
	[DataRow("/// <summary>Gets or sets the name of the item.</summary>\npublic string Name { get; set; }")]
	[DataRow("/// <summary>Indicates whether the item is open.</summary>\npublic bool IsOpen { get; }")]
	[DataRow("/// <summary>Initializes a new instance of the <see cref=\"Sample\"/> class.</summary>\npublic Sample() { }")]
	public void OpeningsBanTheWordsThatTheSignatureAlreadySays(string member)
	{
		Assert.IsNotEmpty(
			DocumentComments.SummaryOpeningViolations(Wrap(member)),
			$"The opening guard should ban:{System.Environment.NewLine}{member}"
		);
	}

	[TestMethod]
	[DataRow("/// <summary>The name of the item, as the user typed it.</summary>\npublic string Name { get; }")]
	[DataRow("/// <summary>Whether the item is open.</summary>\npublic bool IsOpen { get; }")]
	[DataRow("/// <summary>Creates a sample that reads its items from a file.</summary>\npublic Sample() { }")]
	[DataRow("/// <summary>Gets the item from the cache, or <see langword=\"null\"/> when it is absent.</summary>\npublic string? Get() => null;")]
	public void OpeningsLetTheAgreedFormsThrough(string member)
	{
		Assert.IsEmpty(
			DocumentComments.SummaryOpeningViolations(Wrap(member)),
			$"The opening guard should allow:{System.Environment.NewLine}{member}"
		);
	}

	[TestMethod]
	[DataRow("/// <summary>The border of the picker.</summary>\npublic string PickerBorder { get; }")]
	[DataRow("/// <summary>Adds a workspace folder.</summary>\npublic void AddWorkspaceFolder() { }")]
	[DataRow("/// <summary>Whether a language is loaded.</summary>\npublic bool IsLanguageLoaded { get; }")]
	[DataRow("/// <summary>The problem.</summary>\npublic string Problem { get; }")]
	public void RestatementFindsASummaryWhoseWordsAllComeFromTheName(string member)
	{
		Assert.IsNotEmpty(
			DocumentComments.RestatedSummaries(Wrap(member)),
			$"The restatement report should list:{System.Environment.NewLine}{member}"
		);
	}

	[TestMethod]
	[DataRow("/// <summary>The pair <c>(</c> and <c>)</c>.</summary>\npublic string Parentheses { get; }")]
	[DataRow("/// <summary>The space between two buttons, in device-independent pixels.</summary>\npublic double ButtonSpacing { get; }")]
	[DataRow("/// <summary>Adds a folder.</summary>\ninternal void AddFolder() { }")]
	[DataRow("/// <summary>The name.</summary>\nprivate string Name { get; }")]
	public void RestatementLeavesASharpSummaryAndAHiddenMemberAlone(string member)
	{
		Assert.IsEmpty(
			DocumentComments.RestatedSummaries(Wrap(member)),
			$"The restatement report should not list:{System.Environment.NewLine}{member}"
		);
	}

	[TestMethod]
	[DataRow("/// <summary>A fact.</summary>\n/// <list type=\"bullet\">\n/// <item><description>A fact.</description></item>\n/// </list>")]
	[DataRow("/// <summary>A fact.</summary>\n/// <para>A second fact.</para>")]
	[DataRow("/// <inheritdoc/>\n/// <para>A second fact.</para>")]
	public void UnwrappedBlocksFindsAListOrParagraphBesideTheSummary(string comment) =>
		Assert.IsNotEmpty(DocumentComments.UnwrappedBlocks(Declare(comment)), $"The guard should ban:{System.Environment.NewLine}{comment}");

	[TestMethod]
	[DataRow("/// <summary>A fact.</summary>\n/// <remarks>\n/// <para>A second fact.</para>\n/// </remarks>")]
	[DataRow(
		"/// <summary>A fact.</summary>\n/// <exception cref=\"System.ArgumentException\">\n/// A cause:\n/// <list type=\"bullet\">\n/// <item><description>A fact.</description></item>\n/// </list>\n/// </exception>"
	)]
	public void UnwrappedBlocksLetsAListInsideAnElementThrough(string comment) =>
		Assert.IsEmpty(DocumentComments.UnwrappedBlocks(Declare(comment)), $"The guard should allow:{System.Environment.NewLine}{comment}");

	// A comment of the test sits above a member of a class, so the parser attaches it the way it does in the library.
	private static string Declare(string comment) => Wrap(comment + "\npublic string Name { get; }");

	private static string Wrap(string member) =>
		"public sealed class Sample\n{\n" + string.Join('\n', member.Split('\n').Select(line => "\t" + line)) + "\n}\n";
}
