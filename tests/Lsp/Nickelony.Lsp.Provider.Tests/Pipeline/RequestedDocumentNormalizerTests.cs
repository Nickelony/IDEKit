using Nickelony.CodeKit.LanguageFeatures.Navigation;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class RequestedDocumentNormalizerTests
{
	private const string RequestDocumentId = "request-document-id";

	private static readonly string s_requestPath = TestPaths.Script("requested.lua");
	private static readonly string s_otherPath = TestPaths.Script("other.lua");
	private static readonly string s_requestPathInOtherCase = s_requestPath.ToUpperInvariant();

	private static readonly LocalPathComparisonPolicy s_sensitive = LocalPathComparisonPolicy.CaseSensitive;
	private static readonly LocalPathComparisonPolicy s_insensitive = LocalPathComparisonPolicy.CaseInsensitive;

	private static TextPositionRange RangeOf(int line, int start, int end) => new(new TextPosition(line, start), new TextPosition(line, end));

	private static TextDocumentEdit EditOf(string documentId, long? version = null)
	{
		return new TextDocumentEdit(documentId, [new TextEdit(RangeOf(1, 0, 3), "new text")]) { Version = version };
	}

	[TestMethod]
	public void Normalize_ForANullDefinition_ReturnsNull() =>
		Assert.IsNull(RequestedDocumentNormalizer.Normalize((DefinitionLocation?)null, s_requestPath, s_sensitive));

	[TestMethod]
	public void Normalize_ForADefinitionWithoutADocument_ReturnsItUnchanged()
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), documentId: null, selectionRange: RangeOf(2, 1, 4));

		Assert.AreSame(location, RequestedDocumentNormalizer.Normalize(location, s_requestPath, s_sensitive));
	}

	[TestMethod]
	public void Normalize_ForADefinitionInTheRequestedDocument_DropsTheDocumentAndKeepsBothRanges()
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), s_requestPath, selectionRange: RangeOf(2, 1, 4));

		DefinitionLocation? normalized = RequestedDocumentNormalizer.Normalize(location, s_requestPath, s_sensitive);

		Assert.IsNotNull(normalized);
		Assert.IsNull(normalized.DocumentId);
		Assert.AreEqual(RangeOf(2, 0, 5), normalized.TargetRange);
		Assert.AreEqual(RangeOf(2, 1, 4), normalized.SelectionRange);
	}

	[TestMethod]
	public void Normalize_ForADefinitionInAnotherDocument_ReturnsItUnchanged()
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), s_otherPath);

		Assert.AreSame(location, RequestedDocumentNormalizer.Normalize(location, s_requestPath, s_sensitive));
	}

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public void Normalize_ForADefinitionThatDiffersOnlyByCase_FollowsThePathComparison(bool ignoreCase, bool expectedRequested)
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), s_requestPathInOtherCase);

		DefinitionLocation? normalized = RequestedDocumentNormalizer.Normalize(location, s_requestPath, new LocalPathComparisonPolicy(ignoreCase));

		Assert.AreEqual(expectedRequested, normalized!.DocumentId is null);
	}

	[TestMethod]
	public void Normalize_ForReferences_GivesTheRequestedDocumentTheIdentifierOfTheRequestAndKeepsTheRest()
	{
		ReferenceLocation[] locations =
		[
			new(s_requestPath, RangeOf(1, 0, 2)),
			new(s_otherPath, RangeOf(5, 0, 2)),
			new(s_requestPath, RangeOf(9, 3, 7)),
		];

		IReadOnlyList<ReferenceLocation> normalized = RequestedDocumentNormalizer.Normalize(locations, RequestDocumentId, s_requestPath, s_sensitive);

		Assert.HasCount(3, normalized);
		Assert.AreEqual(RequestDocumentId, normalized[0].DocumentId);
		Assert.AreEqual(RangeOf(1, 0, 2), normalized[0].Range);
		Assert.AreSame(locations[1], normalized[1]);
		Assert.AreEqual(RequestDocumentId, normalized[2].DocumentId);
		Assert.AreEqual(RangeOf(9, 3, 7), normalized[2].Range);
	}

	[TestMethod]
	public void Normalize_ForNoReferences_ReturnsAnEmptyList() =>
		Assert.IsEmpty(RequestedDocumentNormalizer.Normalize(Array.Empty<ReferenceLocation>(), RequestDocumentId, s_requestPath, s_sensitive));

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public void Normalize_ForAReferenceThatDiffersOnlyByCase_FollowsThePathComparison(bool ignoreCase, bool expectedRewritten)
	{
		ReferenceLocation[] locations = [new(s_requestPathInOtherCase, RangeOf(1, 0, 2))];

		IReadOnlyList<ReferenceLocation> normalized = RequestedDocumentNormalizer.Normalize(
			locations,
			RequestDocumentId,
			s_requestPath,
			new LocalPathComparisonPolicy(ignoreCase)
		);

		Assert.AreEqual(expectedRewritten ? RequestDocumentId : s_requestPathInOtherCase, normalized.Single().DocumentId);
	}

	[TestMethod]
	public void Normalize_ForANullEdit_ReturnsNull() =>
		Assert.IsNull(RequestedDocumentNormalizer.Normalize((WorkspaceEdit?)null, RequestDocumentId, s_requestPath, s_sensitive));

	[TestMethod]
	public void Normalize_ForAnEdit_GivesTheRequestedDocumentTheIdentifierOfTheRequestAndKeepsItsTextEditsAndVersion()
	{
		TextDocumentEdit requested = EditOf(s_requestPath, version: 12);
		TextDocumentEdit other = EditOf(s_otherPath, version: 3);
		var edit = new WorkspaceEdit([requested, other]);

		WorkspaceEdit? normalized = RequestedDocumentNormalizer.Normalize(edit, RequestDocumentId, s_requestPath, s_sensitive);

		Assert.IsNotNull(normalized);
		Assert.HasCount(2, normalized.DocumentEdits);
		Assert.AreEqual(RequestDocumentId, normalized.DocumentEdits[0].DocumentId);
		Assert.AreEqual(12, normalized.DocumentEdits[0].Version);
		Assert.AreSequenceEqual([.. requested.TextEdits], [.. normalized.DocumentEdits[0].TextEdits]);
		Assert.AreSame(other, normalized.DocumentEdits[1]);
	}

	[TestMethod]
	public void Normalize_ForAnEditWithoutAVersion_KeepsItWithoutAVersion()
	{
		var edit = new WorkspaceEdit([EditOf(s_requestPath)]);

		WorkspaceEdit? normalized = RequestedDocumentNormalizer.Normalize(edit, RequestDocumentId, s_requestPath, s_sensitive);

		Assert.IsNull(normalized!.DocumentEdits.Single().Version);
	}

	[TestMethod]
	public void Normalize_ForAnEditOfADocumentThatDiffersOnlyByCase_FollowsThePathComparison()
	{
		var edit = new WorkspaceEdit([EditOf(s_requestPathInOtherCase)]);

		WorkspaceEdit? caseInsensitive = RequestedDocumentNormalizer.Normalize(edit, RequestDocumentId, s_requestPath, s_insensitive);
		WorkspaceEdit? caseSensitive = RequestedDocumentNormalizer.Normalize(edit, RequestDocumentId, s_requestPath, s_sensitive);

		Assert.AreEqual(RequestDocumentId, caseInsensitive!.DocumentEdits.Single().DocumentId);
		Assert.AreEqual(s_requestPathInOtherCase, caseSensitive!.DocumentEdits.Single().DocumentId);
	}

	[TestMethod]
	public void Normalize_ForCodeActions_KeepsAnActionWithoutAnEditAsItIs()
	{
		CodeAction[] actions = [new CodeAction("Remove the call")];

		IReadOnlyList<CodeAction> normalized = RequestedDocumentNormalizer.Normalize(actions, RequestDocumentId, s_requestPath, s_sensitive);

		Assert.AreSame(actions[0], normalized.Single());
	}

	[TestMethod]
	public void Normalize_ForCodeActions_RewritesTheEditAndKeepsEveryOtherMember()
	{
		var command = new CodeActionCommand("Run it", "run.it", ["argument"]);
		object data = new();

		CodeAction[] actions =
		[
			new CodeAction(
				title: "Fix it",
				edit: new WorkspaceEdit([EditOf(s_requestPath), EditOf(s_otherPath)]),
				kind: "quickfix",
				isPreferred: true,
				data: data,
				command: command
			),
		];

		CodeAction normalized = RequestedDocumentNormalizer.Normalize(actions, RequestDocumentId, s_requestPath, s_sensitive).Single();

		Assert.AreEqual("Fix it", normalized.Title);
		Assert.AreEqual("quickfix", normalized.Kind);
		Assert.IsTrue(normalized.IsPreferred);
		Assert.AreSame(data, normalized.Data);
		Assert.AreEqual(command, normalized.Command);
		Assert.AreSequenceEqual([RequestDocumentId, s_otherPath], [.. normalized.Edit!.DocumentEdits.Select(documentEdit => documentEdit.DocumentId)]);
	}

	[TestMethod]
	public void Normalize_ForCodeActions_KeepsTheOrderOfTheActions()
	{
		CodeAction[] actions =
		[
			new CodeAction("First", new WorkspaceEdit([EditOf(s_otherPath)])),
			new CodeAction("Second"),
			new CodeAction("Third", new WorkspaceEdit([EditOf(s_requestPath)])),
		];

		IReadOnlyList<CodeAction> normalized = RequestedDocumentNormalizer.Normalize(actions, RequestDocumentId, s_requestPath, s_sensitive);

		Assert.AreSequenceEqual(["First", "Second", "Third"], [.. normalized.Select(action => action.Title)]);
	}
}
