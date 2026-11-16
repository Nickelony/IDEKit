using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Testing;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

/// <summary>
/// Pins the tags, the related information and the code link that a <see cref="Diagnostic"/> carries beside its severity
/// and message.
/// </summary>
[TestClass]
public sealed class DiagnosticDetailTests
{
	private static readonly TextPositionRange s_range = new(new TextPosition(2, 1), new TextPosition(2, 8));

	private static DiagnosticRelatedInformation Related(string document = "first.cs", string message = "declared here") =>
		new(TestDocumentUris.Of(document), s_range, message);

	private static Diagnostic Create() => new(DiagnosticSeverity.Hint, "unused", new TextRange(4, 3));

	[TestMethod]
	public void ANewDiagnostic_HasNoTagNoLinkAndNoRelatedInformation()
	{
		Diagnostic diagnostic = Create();

		Assert.AreEqual(DiagnosticTags.None, diagnostic.Tags);
		Assert.IsNull(diagnostic.CodeLink);
		Assert.IsEmpty(diagnostic.RelatedInformation);
	}

	[TestMethod]
	public void TheDetail_IsKeptAsAssigned()
	{
		var diagnostic = new Diagnostic(DiagnosticSeverity.Hint, "unused", new TextRange(4, 3))
		{
			Tags = DiagnosticTags.Unnecessary | DiagnosticTags.Deprecated,
			CodeLink = new Uri("https://example.com/CS8019"),
			RelatedInformation = [Related()],
		};

		Assert.AreEqual(DiagnosticTags.Unnecessary | DiagnosticTags.Deprecated, diagnostic.Tags);
		Assert.AreEqual(new Uri("https://example.com/CS8019"), diagnostic.CodeLink);
		Assert.AreEqual(Related(), Assert.ContainsSingle(diagnostic.RelatedInformation));
	}

	[TestMethod]
	public void CodeLink_RejectsARelativeUri()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new Diagnostic(DiagnosticSeverity.Hint, "unused", new TextRange(0, 1)) { CodeLink = new Uri("docs/CS8019", UriKind.Relative) }
		);
	}

	[TestMethod]
	public void RelatedInformation_TakesACopyOfTheAssignedList()
	{
		List<DiagnosticRelatedInformation> assigned = [Related()];
		var diagnostic = new Diagnostic(DiagnosticSeverity.Hint, "unused", new TextRange(0, 1)) { RelatedInformation = assigned };

		assigned.Add(Related("second.cs"));

		Assert.HasCount(1, diagnostic.RelatedInformation);
	}

	[TestMethod]
	public void RelatedInformation_RejectsANullElementAndTreatsNullAsEmpty()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new Diagnostic(DiagnosticSeverity.Hint, "unused", new TextRange(0, 1)) { RelatedInformation = [null!] }
		);

		Assert.IsEmpty(new Diagnostic(DiagnosticSeverity.Hint, "unused", new TextRange(0, 1)) { RelatedInformation = null! }.RelatedInformation);
	}

	[TestMethod]
	public void Equality_ComparesTheTagsTheLinkAndTheRelatedInformationInOrder()
	{
		static Diagnostic Make(DiagnosticTags tags, string link, params DiagnosticRelatedInformation[] related)
		{
			return new(DiagnosticSeverity.Hint, "unused", new TextRange(4, 3))
			{
				Tags = tags,
				CodeLink = new Uri(link),
				RelatedInformation = related,
			};
		}

		Diagnostic diagnostic = Make(DiagnosticTags.Unnecessary, "https://example.com/a", Related("a.cs"), Related("b.cs"));

		Assert.AreEqual(diagnostic, Make(DiagnosticTags.Unnecessary, "https://example.com/a", Related("a.cs"), Related("b.cs")));

		Assert.AreEqual(
			diagnostic.GetHashCode(),
			Make(DiagnosticTags.Unnecessary, "https://example.com/a", Related("a.cs"), Related("b.cs")).GetHashCode()
		);

		Assert.AreNotEqual(diagnostic, Make(DiagnosticTags.Deprecated, "https://example.com/a", Related("a.cs"), Related("b.cs")));
		Assert.AreNotEqual(diagnostic, Make(DiagnosticTags.Unnecessary, "https://example.com/b", Related("a.cs"), Related("b.cs")));
		Assert.AreNotEqual(diagnostic, Make(DiagnosticTags.Unnecessary, "https://example.com/a", Related("b.cs"), Related("a.cs")));
		Assert.AreNotEqual(diagnostic, Make(DiagnosticTags.Unnecessary, "https://example.com/a", Related("a.cs")));
	}

	[TestMethod]
	public void WithRange_KeepsEveryOtherMember()
	{
		var diagnostic = new Diagnostic(DiagnosticSeverity.Warning, "obsolete", new TextRange(4, 3))
		{
			Source = "csharp",
			Code = "CS0618",
			CodeLink = new Uri("https://example.com/CS0618"),
			Tags = DiagnosticTags.Deprecated,
			RelatedInformation = [Related()],
		};

		Diagnostic moved = diagnostic.WithRange(new TextRange(10, 3));

		Assert.AreEqual(new TextRange(10, 3), moved.Range);
		Assert.AreEqual(diagnostic.Severity, moved.Severity);
		Assert.AreEqual(diagnostic.Message, moved.Message);
		Assert.AreEqual(diagnostic.Source, moved.Source);
		Assert.AreEqual(diagnostic.Code, moved.Code);
		Assert.AreEqual(diagnostic.CodeLink, moved.CodeLink);
		Assert.AreEqual(diagnostic.Tags, moved.Tags);
		Assert.AreSequenceEqual(diagnostic.RelatedInformation, moved.RelatedInformation);
	}

	[TestMethod]
	public void RelatedInformation_KeepsItsValuesAndRejectsANullDocumentOrMessage()
	{
		DiagnosticRelatedInformation related = Related();

		Assert.AreEqual(TestDocumentUris.Of("first.cs"), related.DocumentUri);
		Assert.AreEqual(s_range, related.Range);
		Assert.AreEqual("declared here", related.Message);
		Assert.ThrowsExactly<ArgumentNullException>(() => new DiagnosticRelatedInformation(null!, s_range, "message"));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DiagnosticRelatedInformation(TestDocumentUris.Of("a.cs"), s_range, null!));
	}

	[TestMethod]
	public void SegmentProjection_CarriesTheTagsOfEachDiagnostic()
	{
		IReadOnlyList<Diagnostic> diagnostics =
		[
			new Diagnostic(DiagnosticSeverity.Hint, "unused", new TextRange(1, 4)) { Tags = DiagnosticTags.Unnecessary },
			new Diagnostic(DiagnosticSeverity.Error, "plain", new TextRange(6, 2)),
		];

		IReadOnlyList<DiagnosticSegment> segments = DiagnosticSegmentConversion.Project(diagnostics);

		Assert.AreEqual(DiagnosticTags.Unnecessary, segments[0].Tags);
		Assert.AreEqual(DiagnosticTags.None, segments[1].Tags);
	}

	[TestMethod]
	public void WorkspaceDiagnostic_KeepsTheDetailAndComparesItByValue()
	{
		static WorkspaceDiagnostic Make(params DiagnosticRelatedInformation[] related)
		{
			return new(DiagnosticSeverity.Warning, "obsolete", s_range)
			{
				Tags = DiagnosticTags.Deprecated,
				CodeLink = new Uri("https://example.com/CS0618"),
				RelatedInformation = related,
			};
		}

		WorkspaceDiagnostic diagnostic = Make(Related());

		Assert.AreEqual(DiagnosticTags.Deprecated, diagnostic.Tags);
		Assert.AreEqual(new Uri("https://example.com/CS0618"), diagnostic.CodeLink);
		Assert.AreEqual(diagnostic, Make(Related()));
		Assert.AreEqual(diagnostic.GetHashCode(), Make(Related()).GetHashCode());
		Assert.AreNotEqual(diagnostic, Make(Related("second.cs")));
		Assert.AreNotEqual(diagnostic, Make());

		Assert.ThrowsExactly<ArgumentException>(() =>
			new WorkspaceDiagnostic(DiagnosticSeverity.Hint, "unused", s_range) { CodeLink = new Uri("docs", UriKind.Relative) }
		);
	}
}
