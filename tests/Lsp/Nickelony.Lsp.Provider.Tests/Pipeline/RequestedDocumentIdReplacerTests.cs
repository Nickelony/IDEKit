using Nickelony.CodeKit.LanguageFeatures.Navigation;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class RequestedDocumentIdReplacerTests
{
	private const string RequestDocumentId = "request-document-id";

	private static readonly string s_requestPath = TestPaths.Script("requested.lua");
	private static readonly string s_otherPath = TestPaths.Script("other.lua");
	private static readonly string s_requestPathInOtherCase = s_requestPath.ToUpperInvariant();

	private static readonly LocalPathComparisonPolicy s_sensitive = LocalPathComparisonPolicy.CaseSensitive;
	private static readonly LocalPathComparisonPolicy s_insensitive = LocalPathComparisonPolicy.CaseInsensitive;

	private static TextPositionRange RangeOf(int line, int start, int end) => new(new TextPosition(line, start), new TextPosition(line, end));

	private static TextDocumentEdit EditOf(string documentId, long? version = null) =>
		new TextDocumentEdit(documentId, [new TextEdit(RangeOf(1, 0, 3), "new text")]) { Version = version };

	[TestMethod]
	public void Replace_ForANullDefinition_ReturnsNull() =>
		Assert.IsNull(RequestedDocumentIdReplacer.Replace((DefinitionLocation?)null, s_requestPath, s_sensitive));

	[TestMethod]
	public void Replace_ForADefinitionWithoutADocument_ReturnsItUnchanged()
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), documentId: null, selectionRange: RangeOf(2, 1, 4));
		Assert.AreSame(location, RequestedDocumentIdReplacer.Replace(location, s_requestPath, s_sensitive));
	}

	[TestMethod]
	public void Replace_ForADefinitionInTheRequestedDocument_DropsTheDocumentAndKeepsBothRanges()
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), s_requestPath, selectionRange: RangeOf(2, 1, 4));

		DefinitionLocation? replaced = RequestedDocumentIdReplacer.Replace(location, s_requestPath, s_sensitive);

		Assert.IsNotNull(replaced);
		Assert.IsNull(replaced.DocumentId);
		Assert.AreEqual(RangeOf(2, 0, 5), replaced.TargetRange);
		Assert.AreEqual(RangeOf(2, 1, 4), replaced.SelectionRange);
	}

	[TestMethod]
	public void Replace_ForADefinitionInAnotherDocument_ReturnsItUnchanged()
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), s_otherPath);
		Assert.AreSame(location, RequestedDocumentIdReplacer.Replace(location, s_requestPath, s_sensitive));
	}

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public void Replace_ForADefinitionThatDiffersOnlyByCase_FollowsThePathComparison(bool ignoreCase, bool expectedRequested)
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), s_requestPathInOtherCase);

		DefinitionLocation? replaced = RequestedDocumentIdReplacer.Replace(location, s_requestPath, new LocalPathComparisonPolicy(ignoreCase));

		Assert.AreEqual(expectedRequested, replaced!.DocumentId is null);
	}

	[TestMethod]
	public void Replace_ForReferences_GivesTheRequestedDocumentTheIdentifierOfTheRequestAndKeepsTheRest()
	{
		ReferenceLocation[] locations =
		[
			new(s_requestPath, RangeOf(1, 0, 2)),
			new(s_otherPath, RangeOf(5, 0, 2)),
			new(s_requestPath, RangeOf(9, 3, 7)),
		];

		IReadOnlyList<ReferenceLocation> replaced = RequestedDocumentIdReplacer.Replace(
			locations,
			RequestDocumentId,
			requestFilePath: s_requestPath,
			pathComparison: s_sensitive
		);

		Assert.HasCount(3, replaced);
		Assert.AreEqual(RequestDocumentId, replaced[0].DocumentId);
		Assert.AreEqual(RangeOf(1, 0, 2), replaced[0].Range);
		Assert.AreSame(locations[1], replaced[1]);
		Assert.AreEqual(RequestDocumentId, replaced[2].DocumentId);
		Assert.AreEqual(RangeOf(9, 3, 7), replaced[2].Range);
	}

	[TestMethod]
	public void Replace_ForNoReferences_ReturnsAnEmptyList()
	{
		Assert.IsEmpty(
			RequestedDocumentIdReplacer.Replace(locations: [], RequestDocumentId, requestFilePath: s_requestPath, pathComparison: s_sensitive)
		);
	}

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public void Replace_ForAReferenceThatDiffersOnlyByCase_FollowsThePathComparison(bool ignoreCase, bool expectedRewritten)
	{
		ReferenceLocation[] locations = [new(s_requestPathInOtherCase, RangeOf(1, 0, 2))];

		IReadOnlyList<ReferenceLocation> replaced = RequestedDocumentIdReplacer.Replace(
			locations,
			RequestDocumentId,
			requestFilePath: s_requestPath,
			pathComparison: new LocalPathComparisonPolicy(ignoreCase)
		);

		Assert.AreEqual(expectedRewritten ? RequestDocumentId : s_requestPathInOtherCase, replaced.Single().DocumentId);
	}

	[TestMethod]
	public void Replace_ForANullEdit_ReturnsNull()
	{
		Assert.IsNull(
			RequestedDocumentIdReplacer.Replace(
				edit: (WorkspaceEdit?)null,
				RequestDocumentId,
				requestFilePath: s_requestPath,
				pathComparison: s_sensitive
			)
		);
	}

	[TestMethod]
	public void Replace_ForAnEdit_GivesTheRequestedDocumentTheIdentifierOfTheRequestAndKeepsItsTextEditsAndVersion()
	{
		TextDocumentEdit requested = EditOf(s_requestPath, version: 12);
		TextDocumentEdit other = EditOf(s_otherPath, version: 3);

		var edit = new WorkspaceEdit([requested, other]);

		WorkspaceEdit? replaced = RequestedDocumentIdReplacer.Replace(
			edit,
			RequestDocumentId,
			requestFilePath: s_requestPath,
			pathComparison: s_sensitive
		);

		Assert.IsNotNull(replaced);
		Assert.HasCount(2, replaced.DocumentEdits);
		Assert.AreEqual(RequestDocumentId, replaced.DocumentEdits[0].DocumentId);
		Assert.AreEqual(12, replaced.DocumentEdits[0].Version);
		Assert.AreSequenceEqual([.. requested.TextEdits], [.. replaced.DocumentEdits[0].TextEdits]);
		Assert.AreSame(other, replaced.DocumentEdits[1]);
	}

	[TestMethod]
	public void Replace_ForAnEditWithoutAVersion_KeepsItWithoutAVersion()
	{
		var edit = new WorkspaceEdit([EditOf(s_requestPath)]);

		WorkspaceEdit? replaced = RequestedDocumentIdReplacer.Replace(
			edit,
			RequestDocumentId,
			requestFilePath: s_requestPath,
			pathComparison: s_sensitive
		);

		Assert.IsNull(replaced!.DocumentEdits.Single().Version);
	}

	[TestMethod]
	public void Replace_ForAnEditOfADocumentThatDiffersOnlyByCase_FollowsThePathComparison()
	{
		var edit = new WorkspaceEdit([EditOf(s_requestPathInOtherCase)]);

		WorkspaceEdit? caseInsensitive = RequestedDocumentIdReplacer.Replace(
			edit,
			RequestDocumentId,
			requestFilePath: s_requestPath,
			pathComparison: s_insensitive
		);

		WorkspaceEdit? caseSensitive = RequestedDocumentIdReplacer.Replace(
			edit,
			RequestDocumentId,
			requestFilePath: s_requestPath,
			pathComparison: s_sensitive
		);

		Assert.AreEqual(RequestDocumentId, caseInsensitive!.DocumentEdits.Single().DocumentId);
		Assert.AreEqual(s_requestPathInOtherCase, caseSensitive!.DocumentEdits.Single().DocumentId);
	}

	[TestMethod]
	public void Replace_ForCodeActions_KeepsAnActionWithoutAnEditAsItIs()
	{
		CodeAction[] actions = [new CodeAction("Remove the call")];

		IReadOnlyList<CodeAction> replaced = RequestedDocumentIdReplacer.Replace(
			actions,
			RequestDocumentId,
			requestFilePath: s_requestPath,
			pathComparison: s_sensitive
		);

		Assert.AreSame(actions[0], replaced.Single());
	}

	[TestMethod]
	public void Replace_ForCodeActions_RewritesTheEditAndKeepsEveryOtherMember()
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
				data,
				command
			),
		];

		CodeAction replaced = RequestedDocumentIdReplacer
			.Replace(actions, RequestDocumentId, requestFilePath: s_requestPath, pathComparison: s_sensitive)
			.Single();

		Assert.AreEqual("Fix it", replaced.Title);
		Assert.AreEqual("quickfix", replaced.Kind);
		Assert.IsTrue(replaced.IsPreferred);
		Assert.AreSame(data, replaced.Data);
		Assert.AreEqual(command, replaced.Command);
		Assert.AreSequenceEqual([RequestDocumentId, s_otherPath], [.. replaced.Edit!.DocumentEdits.Select(documentEdit => documentEdit.DocumentId)]);
	}

	[TestMethod]
	public void Replace_ForCodeActions_KeepsTheOrderOfTheActions()
	{
		CodeAction[] actions =
		[
			new CodeAction("First", new WorkspaceEdit([EditOf(s_otherPath)])),
			new CodeAction("Second"),
			new CodeAction("Third", new WorkspaceEdit([EditOf(s_requestPath)])),
		];

		IReadOnlyList<CodeAction> replaced = RequestedDocumentIdReplacer.Replace(
			actions,
			RequestDocumentId,
			requestFilePath: s_requestPath,
			pathComparison: s_sensitive
		);

		Assert.AreSequenceEqual(["First", "Second", "Third"], [.. replaced.Select(action => action.Title)]);
	}
}
