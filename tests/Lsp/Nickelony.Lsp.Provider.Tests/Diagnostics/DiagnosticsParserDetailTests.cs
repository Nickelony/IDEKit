using System.Collections.ObjectModel;
using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Lsp.Protocol;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class DiagnosticsParserDetailTests
{
	private const string Content = "using System;\nusing System.Linq;\nint a;\n";

	private static readonly DocumentUri s_document = TestDocumentUris.Of(TestPaths.Script("test.cs"));
	private static readonly DocumentUri s_other = TestDocumentUris.Of(TestPaths.Script("other.cs"));

	[TestMethod]
	public void TryParse_MapsTheTagsOfADiagnosticToFlags()
	{
		Diagnostic diagnostic = ParseSingle(Payload() with { Tags = [DiagnosticTag.Unnecessary, DiagnosticTag.Deprecated] });
		Assert.AreEqual(DiagnosticTags.Unnecessary | DiagnosticTags.Deprecated, diagnostic.Tags);
	}

	[TestMethod]
	public void TryParse_IgnoresATagThatTheLibraryDoesNotDefine()
	{
		Diagnostic diagnostic = ParseSingle(Payload() with { Tags = [(DiagnosticTag)42, DiagnosticTag.Deprecated] });
		Assert.AreEqual(DiagnosticTags.Deprecated, diagnostic.Tags);
	}

	[TestMethod]
	public void TryParse_WithoutTags_LeavesTheTagsEmpty() => Assert.AreEqual(DiagnosticTags.None, ParseSingle(Payload()).Tags);

	[TestMethod]
	public void TryParse_AddsTheDeprecatedTagForACodeThatThePolicyLists_AndKeepsTheTagsOfTheServer()
	{
		DiagnosticMappingPolicy policy = DiagnosticMappingPolicy.Default with { DeprecatedCodes = new HashSet<string> { "CS0618" } };
		DiagnosticPayload obsolete = Payload() with { Code = JsonSerializer.SerializeToElement("CS0618"), Tags = [DiagnosticTag.Unnecessary] };

		Assert.AreEqual(DiagnosticTags.Unnecessary | DiagnosticTags.Deprecated, ParseSingle(obsolete, policy: policy).Tags);

		Assert.AreEqual(
			DiagnosticTags.Unnecessary,
			ParseSingle(obsolete with { Code = JsonSerializer.SerializeToElement("CS0612") }, policy: policy).Tags
		);

		Assert.AreEqual(DiagnosticTags.Unnecessary, ParseSingle(obsolete).Tags);
	}

	[TestMethod]
	public void TryParse_MapsTheCodeDescriptionToAnAbsoluteLink()
	{
		Diagnostic diagnostic = ParseSingle(Payload() with { CodeDescription = new CodeDescriptionPayload("https://example.com/docs/CS0618") });
		Assert.AreEqual(new Uri("https://example.com/docs/CS0618"), diagnostic.CodeLink);
	}

	[TestMethod]
	[DataRow(null, DisplayName = "None")]
	[DataRow("", DisplayName = "Empty")]
	[DataRow("docs/CS0618", DisplayName = "Relative")]
	public void TryParse_LeavesNoLinkForACodeDescriptionThatIsNoAbsoluteUri(string? href)
	{
		Diagnostic diagnostic = ParseSingle(Payload() with { CodeDescription = new CodeDescriptionPayload(href) });
		Assert.IsNull(diagnostic.CodeLink);
	}

	[TestMethod]
	public void TryParse_MapsTheRelatedLocationsInTheServersOrder()
	{
		Diagnostic diagnostic = ParseSingle(
			Payload() with
			{
				RelatedInformation =
				[
					Related(uri: s_other, line: 4, startCharacter: 2, endCharacter: 6, message: "first declared here"),
					Related(uri: s_other, line: 9, startCharacter: 0, endCharacter: 1, message: "second"),
				],
			}
		);

		Assert.HasCount(2, diagnostic.RelatedInformation);
		Assert.AreEqual(s_other, diagnostic.RelatedInformation[0].DocumentUri);
		Assert.AreEqual(new TextPositionRange(new TextPosition(4, 2), new TextPosition(4, 6)), diagnostic.RelatedInformation[0].Range);
		Assert.AreEqual("first declared here", diagnostic.RelatedInformation[0].Message);
		Assert.AreEqual("second", diagnostic.RelatedInformation[1].Message);
	}

	[TestMethod]
	public void TryParse_NamesALocationInTheDocumentOfTheDiagnosticByTheUriOfTheDocument()
	{
		var spelledDifferently = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };
		string serverUri = s_document.ToString().ToUpperInvariant().Replace("FILE:", "file:", StringComparison.Ordinal);

		Diagnostic diagnostic = ParseSingle(
			Payload() with
			{
				RelatedInformation = [Related(uri: serverUri, line: 0, startCharacter: 0, endCharacter: 5, message: "same file")],
			},

			new RelatedInformationContext(FileUriAuthorityPolicy.LocalOnly, ServerPositionMapper.None, spelledDifferently.Comparer)
		);

		Assert.AreSame(s_document, Assert.ContainsSingle(diagnostic.RelatedInformation).DocumentUri);
	}

	[TestMethod]
	public void TryParse_DropsARelatedLocationWithoutAUsableUriOrRangeAndKeepsTheOthers()
	{
		Diagnostic diagnostic = ParseSingle(
			Payload() with
			{
				RelatedInformation =
				[
					new DiagnosticRelatedInformationPayload(Location: null, Message: "no location"),
					new DiagnosticRelatedInformationPayload(new LocationPayload(Uri: "not a uri", Range: Range(0, 0, 1)), Message: "bad uri"),
					new DiagnosticRelatedInformationPayload(new LocationPayload(s_other.ToString(), Range: null), Message: "no range"),
					new DiagnosticRelatedInformationPayload(new LocationPayload(s_other.ToString(), Range(3, 5, 2)), Message: "reversed"),
					Related(uri: s_other, line: 1, startCharacter: 1, endCharacter: 2, message: "kept"),
				],
			}
		);

		Assert.AreEqual("kept", Assert.ContainsSingle(diagnostic.RelatedInformation).Message);
	}

	[TestMethod]
	public void TryParse_KeepsARelatedLocationWithoutAMessageAsEmptyText()
	{
		Diagnostic diagnostic = ParseSingle(
			Payload() with
			{
				RelatedInformation =
				[
					new DiagnosticRelatedInformationPayload(new LocationPayload(s_other.ToString(), Range(0, 0, 1)), Message: null),
				],
			}
		);

		Assert.AreEqual(string.Empty, Assert.ContainsSingle(diagnostic.RelatedInformation).Message);
	}

	[TestMethod]
	public void TryParse_CountsTheRelatedRangeOfAnotherDocumentInTheHostsLines()
	{
		// The server also ends a line at U+2028, which the host does not, so the line of the server's range is the second line of the host.
		string otherText = "first" + (char)0x2028 + "second";
		var positions = new ServerPositionMapper(LineTerminatorMode.Unicode, uri => uri == s_other ? otherText : null);

		Diagnostic diagnostic = ParseSingle(
			Payload() with
			{
				RelatedInformation = [Related(uri: s_other, line: 1, startCharacter: 0, endCharacter: 6, message: "second line")],
			},

			new RelatedInformationContext(FileUriAuthorityPolicy.LocalOnly, positions, new DocumentIdentityPolicy().Comparer)
		);

		Assert.AreEqual(
			new TextPositionRange(new TextPosition(0, 6), new TextPosition(0, 12)),
			Assert.ContainsSingle(diagnostic.RelatedInformation).Range
		);
	}

	[TestMethod]
	public void TryParse_KeepsTheRawPayloadOfTheEntryForTheCodeActionContext()
	{
		DiagnosticPayload payload = Payload() with
		{
			Tags = [DiagnosticTag.Unnecessary],
			RelatedInformation = [Related(uri: s_other, line: 1, startCharacter: 1, endCharacter: 2, message: "kept")],
		};

		Assert.IsTrue(TryParse(payload, relatedInformation: null, out ParsedDiagnostics? parsed));
		Assert.AreSame(payload, parsed!.Entries[0].Payload);
	}

	[TestMethod]
	public void WorkspaceParse_MapsTheTagsTheLinkAndTheRelatedLocationsOfADiagnostic()
	{
		DiagnosticPayload payload = Payload() with
		{
			Tags = [DiagnosticTag.Deprecated],
			CodeDescription = new CodeDescriptionPayload("https://example.com/CS0618"),
			RelatedInformation = [Related(uri: s_other, line: 2, startCharacter: 1, endCharacter: 3, message: "declared here")],
		};

		ReadOnlyCollection<WorkspaceDiagnostic> parsed = WorkspaceDiagnosticsParser.Parse([payload], DiagnosticMappingPolicy.Default, s_document);

		WorkspaceDiagnostic diagnostic = Assert.ContainsSingle(parsed);

		Assert.AreEqual(DiagnosticTags.Deprecated, diagnostic.Tags);
		Assert.AreEqual(new Uri("https://example.com/CS0618"), diagnostic.CodeLink);

		Assert.AreEqual(
			new DiagnosticRelatedInformation(s_other, new TextPositionRange(new TextPosition(2, 1), new TextPosition(2, 3)), "declared here"),
			Assert.ContainsSingle(diagnostic.RelatedInformation)
		);
	}

	[TestMethod]
	public void WorkspaceParse_OfTheSamePayloadTwice_GivesEqualDiagnostics()
	{
		DiagnosticPayload payload = Payload() with
		{
			Tags = [DiagnosticTag.Unnecessary],
			RelatedInformation = [Related(uri: s_other, line: 2, startCharacter: 1, endCharacter: 3, message: "declared here")],
		};

		Assert.AreEqual(
			Assert.ContainsSingle(WorkspaceDiagnosticsParser.Parse([payload], DiagnosticMappingPolicy.Default, s_document)),
			Assert.ContainsSingle(WorkspaceDiagnosticsParser.Parse([payload], DiagnosticMappingPolicy.Default, s_document))
		);
	}

	private static DiagnosticPayload Payload()
	{
		return new DiagnosticPayload(
			Range: Range(line: 1, startCharacter: 0, endCharacter: 6),
			Severity: Protocol.DiagnosticSeverity.Hint,
			Message: "Unnecessary using directive.",
			Source: "csharp",
			Code: null
		);
	}

	private static RangePayload Range(int line, int startCharacter, int endCharacter) =>
		new(new PositionPayload(line, startCharacter), new PositionPayload(line, endCharacter));

	private static DiagnosticRelatedInformationPayload Related(DocumentUri uri, int line, int startCharacter, int endCharacter, string message) =>
		Related(uri: uri.ToString(), line, startCharacter, endCharacter, message);

	private static DiagnosticRelatedInformationPayload Related(string uri, int line, int startCharacter, int endCharacter, string message) =>
		new(new LocationPayload(uri, Range(line, startCharacter, endCharacter)), message);

	private static bool TryParse(
		DiagnosticPayload payload,
		RelatedInformationContext? relatedInformation,
		out ParsedDiagnostics? parsed,
		DiagnosticMappingPolicy? policy = null
	)
	{
		return DiagnosticsParser.TryParse(
			parameters: new Protocol.PublishDiagnosticsParams(Uri: null, Version: 1, Diagnostics: [payload]),
			documentUri: s_document,
			Content,
			documentVersion: 1,
			policy: policy ?? DiagnosticMappingPolicy.Default,
			lineTerminators: LineTerminatorMode.Standard,
			publishedDiagnostics: out parsed,
			relatedInformation
		);
	}

	private static Diagnostic ParseSingle(
		DiagnosticPayload payload,
		RelatedInformationContext? relatedInformation = null,
		DiagnosticMappingPolicy? policy = null
	)
	{
		Assert.IsTrue(TryParse(payload, relatedInformation, out ParsedDiagnostics? parsed, policy));
		return Assert.ContainsSingle(parsed!.Diagnostics);
	}
}
