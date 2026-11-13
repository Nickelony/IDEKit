using Nickelony.CodeKit.Editor.Problems;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class ProblemEntryTests
{
	private static readonly DocumentUri s_document = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "entry.cs"));
	private static readonly TextPositionRange s_range = new(new TextPosition(3, 1), new TextPosition(3, 9));

	[TestMethod]
	public void ANewEntry_HasNoTagNoLinkAndNoRelatedInformation()
	{
		var entry = new ProblemEntry(DocumentUri: s_document, Severity: DiagnosticSeverity.Warning, Message: "unused", Range: s_range);

		Assert.AreEqual(DiagnosticTags.None, entry.Tags);
		Assert.IsNull(entry.CodeLink);
		Assert.IsEmpty(entry.RelatedInformation);
	}

	[TestMethod]
	public void TheTrackerKeepsTheDetailOfAnEntry_WhenItFilesTheEntryUnderADocument()
	{
		DocumentUri other = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "other.cs"));
		ProblemRelatedInformation related = new(other, s_range, "declared here");

		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(
			s_document,

			[
				new ProblemEntry(DocumentUri: s_document, Severity: DiagnosticSeverity.Hint, Message: "unused", Range: s_range)
				{
					Code = "CS8019",
					CodeLink = new Uri("https://example.com/CS8019"),
					Tags = DiagnosticTags.Unnecessary,
					RelatedInformation = [related],
				},
			]
		);

		ProblemEntry stored = tracker.Groups.SelectMany(static group => group.Children).SelectMany(static file => file.Entries).Single();

		Assert.AreEqual(DiagnosticTags.Unnecessary, stored.Tags);
		Assert.AreEqual(new Uri("https://example.com/CS8019"), stored.CodeLink);
		Assert.AreEqual(related, Assert.ContainsSingle(stored.RelatedInformation));
	}
}
