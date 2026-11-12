using Nickelony.CodeKit.LanguageFeatures.Navigation;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class RequestedDocumentUriReplacerTests
{
	private static readonly string s_requestPath = TestPaths.Script("requested.lua");

	// A second instance of the document that the locations name, so a rewritten location is told from an untouched one by its instance.
	private static readonly DocumentUri RequestDocumentUri = DocumentUri.FromLocalPath(s_requestPath);

	private static readonly string s_otherPath = TestPaths.Script("other.lua");
	private static readonly string s_requestPathInOtherCase = s_requestPath.ToUpperInvariant();

	private static readonly DocumentUriComparer s_sensitive = ComparerOf(LocalPathComparisonPolicy.CaseSensitive);
	private static readonly DocumentUriComparer s_insensitive = ComparerOf(LocalPathComparisonPolicy.CaseInsensitive);

	private static DocumentUriComparer ComparerOf(LocalPathComparisonPolicy comparison) =>
		new DocumentIdentityPolicy { FileDefault = comparison }.Comparer;

	private static TextPositionRange RangeOf(int line, int start, int end) => new(new TextPosition(line, start), new TextPosition(line, end));

	private static TextDocumentEdit EditOf(DocumentUri documentUri, long? version = null) =>
		new(documentUri, [new TextEdit(RangeOf(1, 0, 3), "new text")]) { Version = version };

	[TestMethod]
	public void Replace_ForANullDefinition_ReturnsNull() =>
		Assert.IsNull(RequestedDocumentUriReplacer.Replace((DefinitionLocation?)null, RequestDocumentUri, s_sensitive));

	[TestMethod]
	public void Replace_ForADefinitionWithoutADocument_ReturnsItUnchanged()
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), documentUri: null, selectionRange: RangeOf(2, 1, 4));
		Assert.AreSame(location, RequestedDocumentUriReplacer.Replace(location, RequestDocumentUri, s_sensitive));
	}

	[TestMethod]
	public void Replace_ForADefinitionInTheRequestedDocument_DropsTheDocumentAndKeepsBothRanges()
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), TestDocumentUris.Of(s_requestPath), selectionRange: RangeOf(2, 1, 4));

		DefinitionLocation? replaced = RequestedDocumentUriReplacer.Replace(location, RequestDocumentUri, s_sensitive);

		Assert.IsNotNull(replaced);
		Assert.IsNull(replaced.DocumentUri);
		Assert.AreEqual(RangeOf(2, 0, 5), replaced.TargetRange);
		Assert.AreEqual(RangeOf(2, 1, 4), replaced.SelectionRange);
	}

	[TestMethod]
	public void Replace_ForADefinitionInAnotherDocument_ReturnsItUnchanged()
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), TestDocumentUris.Of(s_otherPath));
		Assert.AreSame(location, RequestedDocumentUriReplacer.Replace(location, RequestDocumentUri, s_sensitive));
	}

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public void Replace_ForADefinitionThatDiffersOnlyByCase_FollowsTheDocumentIdentity(bool ignoreCase, bool expectedRequested)
	{
		var location = new DefinitionLocation(RangeOf(2, 0, 5), TestDocumentUris.Of(s_requestPathInOtherCase));

		DefinitionLocation? replaced = RequestedDocumentUriReplacer.Replace(location, RequestDocumentUri, ComparerOf(new LocalPathComparisonPolicy(ignoreCase)));

		Assert.AreEqual(expectedRequested, replaced!.DocumentUri is null);
	}

	[TestMethod]
	public void Replace_ForReferences_GivesTheRequestedDocumentTheIdentifierOfTheRequestAndKeepsTheRest()
	{
		ReferenceLocation[] locations =
		[
			new(TestDocumentUris.Of(s_requestPath), RangeOf(1, 0, 2)),
			new(TestDocumentUris.Of(s_otherPath), RangeOf(5, 0, 2)),
			new(TestDocumentUris.Of(s_requestPath), RangeOf(9, 3, 7)),
		];

		IReadOnlyList<ReferenceLocation> replaced = RequestedDocumentUriReplacer.Replace(
			locations,
			RequestDocumentUri,
			comparer: s_sensitive
		);

		Assert.HasCount(3, replaced);
		Assert.AreEqual(RequestDocumentUri, replaced[0].DocumentUri);
		Assert.AreEqual(RangeOf(1, 0, 2), replaced[0].Range);
		Assert.AreSame(locations[1], replaced[1]);
		Assert.AreEqual(RequestDocumentUri, replaced[2].DocumentUri);
		Assert.AreEqual(RangeOf(9, 3, 7), replaced[2].Range);
	}

	[TestMethod]
	public void Replace_ForNoReferences_ReturnsAnEmptyList()
	{
		Assert.IsEmpty(
			RequestedDocumentUriReplacer.Replace(locations: [], RequestDocumentUri, comparer: s_sensitive)
		);
	}

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public void Replace_ForAReferenceThatDiffersOnlyByCase_FollowsTheDocumentIdentity(bool ignoreCase, bool expectedRewritten)
	{
		ReferenceLocation[] locations = [new(TestDocumentUris.Of(s_requestPathInOtherCase), RangeOf(1, 0, 2))];

		IReadOnlyList<ReferenceLocation> replaced = RequestedDocumentUriReplacer.Replace(
			locations,
			RequestDocumentUri,
			comparer: ComparerOf(new LocalPathComparisonPolicy(ignoreCase))
		);

		Assert.AreEqual(expectedRewritten ? RequestDocumentUri : TestDocumentUris.Of(s_requestPathInOtherCase), replaced.Single().DocumentUri);
	}

	[TestMethod]
	public void Replace_ForANullEdit_ReturnsNull()
	{
		Assert.IsNull(
			RequestedDocumentUriReplacer.Replace(
				edit: (WorkspaceEdit?)null,
				RequestDocumentUri,
				comparer: s_sensitive
			)
		);
	}

	[TestMethod]
	public void Replace_ForAnEdit_GivesTheRequestedDocumentTheIdentifierOfTheRequestAndKeepsItsTextEditsAndVersion()
	{
		TextDocumentEdit requested = EditOf(TestDocumentUris.Of(s_requestPath), version: 12);
		TextDocumentEdit other = EditOf(TestDocumentUris.Of(s_otherPath), version: 3);

		var edit = new WorkspaceEdit([requested, other]);

		WorkspaceEdit? replaced = RequestedDocumentUriReplacer.Replace(
			edit,
			RequestDocumentUri,
			comparer: s_sensitive
		);

		Assert.IsNotNull(replaced);
		Assert.HasCount(2, replaced.DocumentEdits);
		Assert.AreEqual(RequestDocumentUri, replaced.DocumentEdits[0].DocumentUri);
		Assert.AreEqual(12, replaced.DocumentEdits[0].Version);
		Assert.AreSequenceEqual([.. requested.TextEdits], [.. replaced.DocumentEdits[0].TextEdits]);
		Assert.AreSame(other, replaced.DocumentEdits[1]);
	}

	[TestMethod]
	public void Replace_ForAnEditWithoutAVersion_KeepsItWithoutAVersion()
	{
		var edit = new WorkspaceEdit([EditOf(TestDocumentUris.Of(s_requestPath))]);

		WorkspaceEdit? replaced = RequestedDocumentUriReplacer.Replace(
			edit,
			RequestDocumentUri,
			comparer: s_sensitive
		);

		Assert.IsNull(replaced!.DocumentEdits.Single().Version);
	}

	[TestMethod]
	public void Replace_ForAnEditOfADocumentThatDiffersOnlyByCase_FollowsTheDocumentIdentity()
	{
		var edit = new WorkspaceEdit([EditOf(TestDocumentUris.Of(s_requestPathInOtherCase))]);

		WorkspaceEdit? caseInsensitive = RequestedDocumentUriReplacer.Replace(
			edit,
			RequestDocumentUri,
			comparer: s_insensitive
		);

		WorkspaceEdit? caseSensitive = RequestedDocumentUriReplacer.Replace(
			edit,
			RequestDocumentUri,
			comparer: s_sensitive
		);

		Assert.AreEqual(RequestDocumentUri, caseInsensitive!.DocumentEdits.Single().DocumentUri);
		Assert.AreEqual(TestDocumentUris.Of(s_requestPathInOtherCase).ToString(), caseSensitive!.DocumentEdits.Single().DocumentUri.ToString());
	}

	[TestMethod]
	public void Replace_ForCodeActions_KeepsAnActionWithoutAnEditAsItIs()
	{
		CodeAction[] actions = [new CodeAction("Remove the call")];

		IReadOnlyList<CodeAction> replaced = RequestedDocumentUriReplacer.Replace(
			actions,
			RequestDocumentUri,
			comparer: s_sensitive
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
				edit: new WorkspaceEdit([EditOf(TestDocumentUris.Of(s_requestPath)), EditOf(TestDocumentUris.Of(s_otherPath))]),
				kind: "quickfix",
				isPreferred: true,
				data,
				command
			),
		];

		CodeAction replaced = RequestedDocumentUriReplacer
			.Replace(actions, RequestDocumentUri, comparer: s_sensitive)
			.Single();

		Assert.AreEqual("Fix it", replaced.Title);
		Assert.AreEqual("quickfix", replaced.Kind);
		Assert.IsTrue(replaced.IsPreferred);
		Assert.AreSame(data, replaced.Data);
		Assert.AreEqual(command, replaced.Command);
		Assert.AreSequenceEqual([RequestDocumentUri, TestDocumentUris.Of(s_otherPath)], [.. replaced.Edit!.DocumentEdits.Select(documentEdit => documentEdit.DocumentUri)]);
	}

	[TestMethod]
	public void Replace_ForCodeActions_KeepsTheOrderOfTheActions()
	{
		CodeAction[] actions =
		[
			new CodeAction("First", new WorkspaceEdit([EditOf(TestDocumentUris.Of(s_otherPath))])),
			new CodeAction("Second"),
			new CodeAction("Third", new WorkspaceEdit([EditOf(TestDocumentUris.Of(s_requestPath))])),
		];

		IReadOnlyList<CodeAction> replaced = RequestedDocumentUriReplacer.Replace(
			actions,
			RequestDocumentUri,
			comparer: s_sensitive
		);

		Assert.AreSequenceEqual(["First", "Second", "Third"], [.. replaced.Select(action => action.Title)]);
	}
}
