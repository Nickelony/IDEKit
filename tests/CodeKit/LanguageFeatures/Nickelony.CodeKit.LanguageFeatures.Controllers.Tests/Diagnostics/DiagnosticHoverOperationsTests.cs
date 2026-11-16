using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class DiagnosticHoverOperationsTests
{
	private static readonly TextPositionRange s_range = new(new TextPosition(11, 4), new TextPosition(11, 9));

	private static DocumentUri FileUri(string name) => DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "diagnostic-hover", name));

	private static Diagnostic Plain() => new(DiagnosticSeverity.Warning, "Unused variable", new TextRange(0, 3));

	[TestMethod]
	public void BuildMarkdown_OfAPlainDiagnostic_ShowsTheSeverityAndTheMessage() =>
		Assert.AreEqual("**Warning**: Unused variable", DiagnosticHoverOperations.BuildMarkdown(Plain()));

	[TestMethod]
	public void BuildMarkdown_ShowsTheSourceAndTheCodeAsText_WhenThereIsNoLink()
	{
		var diagnostic = new Diagnostic(DiagnosticSeverity.Error, "Missing name", new TextRange(0, 3)) { Source = "csharp", Code = "CS0103" };
		Assert.AreEqual("**Error**: Missing name\n\ncsharp CS0103", DiagnosticHoverOperations.BuildMarkdown(diagnostic));
	}

	[TestMethod]
	public void BuildMarkdown_ShowsTheCodeAsALink_WhenTheProducerGaveOne()
	{
		var diagnostic = new Diagnostic(DiagnosticSeverity.Warning, "Obsolete call", new TextRange(0, 3))
		{
			Source = "csharp",
			Code = "CS0618",
			CodeLink = new Uri("https://learn.example.com/CS0618"),
		};

		Assert.AreEqual(
			"**Warning**: Obsolete call\n\ncsharp [CS0618](<https://learn.example.com/CS0618>)",
			DiagnosticHoverOperations.BuildMarkdown(diagnostic)
		);
	}

	[TestMethod]
	public void BuildMarkdown_ListsEachRelatedPlaceAsALinkOfItsOwnScheme()
	{
		var diagnostic = new Diagnostic(DiagnosticSeverity.Error, "Duplicate name", new TextRange(0, 3))
		{
			RelatedInformation =
			[
				new DiagnosticRelatedInformation(FileUri("Program.cs"), s_range, "first declared here"),

				new DiagnosticRelatedInformation(
					FileUri("Other.cs"),
					new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)),
					string.Empty
				),
			],
		};

		Assert.AreEqual(
			"**Error**: Duplicate name\n\n- [Program.cs:12:5](diagnostic-related:0) first declared here\n- [Other.cs:1:1](diagnostic-related:1)",
			DiagnosticHoverOperations.BuildMarkdown(diagnostic)
		);
	}

	[TestMethod]
	public void BuildMarkdown_NamesAPlaceWithTheLabelOfTheHost()
	{
		var diagnostic = new Diagnostic(DiagnosticSeverity.Error, "Duplicate name", new TextRange(0, 3))
		{
			RelatedInformation = [new DiagnosticRelatedInformation(FileUri("Program.cs"), s_range, "first declared here")],
		};

		Assert.Contains(
			"[line 12](diagnostic-related:0)",
			DiagnosticHoverOperations.BuildMarkdown(diagnostic, place => $"line {place.Range.Start.Line + 1}")
		);
	}

	[TestMethod]
	public void BuildMarkdown_EscapesTheTextOfTheDiagnostic()
	{
		var diagnostic = new Diagnostic(DiagnosticSeverity.Error, "Cannot convert List<int> to `int[]` in *a_b*", new TextRange(0, 3))
		{
			Source = "ls_*",
			RelatedInformation = [new DiagnosticRelatedInformation(FileUri("a_b.cs"), s_range, "see [x]")],
		};

		string markdown = DiagnosticHoverOperations.BuildMarkdown(diagnostic);

		Assert.Contains("Cannot convert List\\<int\\> to \\`int\\[\\]\\` in \\*a\\_b\\*", markdown);
		Assert.Contains("ls\\_\\*", markdown);
		Assert.Contains("[a\\_b.cs:12:5](diagnostic-related:0) see \\[x\\]", markdown);
	}

	[TestMethod]
	public void TryGetRelatedInformation_ReadsBackTheLinkOfEachPlace()
	{
		var first = new DiagnosticRelatedInformation(FileUri("a.cs"), s_range, "first");
		var second = new DiagnosticRelatedInformation(FileUri("b.cs"), s_range, "second");
		var diagnostic = new Diagnostic(DiagnosticSeverity.Error, "Duplicate name", new TextRange(0, 3)) { RelatedInformation = [first, second] };

		Assert.IsTrue(
			DiagnosticHoverOperations.TryGetRelatedInformation(diagnostic, new Uri("diagnostic-related:1"), out DiagnosticRelatedInformation? found)
		);

		Assert.AreSame(second, found);

		Assert.IsTrue(DiagnosticHoverOperations.TryGetRelatedInformation(diagnostic, new Uri("DIAGNOSTIC-RELATED:0"), out found));
		Assert.AreSame(first, found);
	}

	[TestMethod]
	[DataRow("diagnostic-related:2", DisplayName = "PastTheList")]
	[DataRow("diagnostic-related:-1", DisplayName = "Negative")]
	[DataRow("diagnostic-related:x", DisplayName = "NoNumber")]
	[DataRow("https://example.com/0", DisplayName = "OtherScheme")]
	public void TryGetRelatedInformation_RejectsALinkThatNamesNoPlaceOfTheDiagnostic(string link)
	{
		var place = new DiagnosticRelatedInformation(FileUri("a.cs"), s_range, "first");
		var diagnostic = new Diagnostic(DiagnosticSeverity.Error, "Duplicate name", new TextRange(0, 3)) { RelatedInformation = [place, place] };

		Assert.IsFalse(DiagnosticHoverOperations.TryGetRelatedInformation(diagnostic, new Uri(link), out DiagnosticRelatedInformation? found));
		Assert.IsNull(found);
	}

	[TestMethod]
	public void ANullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => DiagnosticHoverOperations.BuildMarkdown(null!));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DiagnosticHoverOperations.TryGetRelatedInformation(null!, new Uri("diagnostic-related:0"), out _)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => DiagnosticHoverOperations.TryGetRelatedInformation(Plain(), null!, out _));
	}
}
