namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class WorkspaceEditPayloadClonerTests
{
	[TestMethod]
	public void CloneChangeMap_ClonesNestedEditLists()
	{
		List<TextEditPayload> edits = [new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)), "x")];

		var source = new Dictionary<string, IReadOnlyList<TextEditPayload>?> { ["file:///workspace/first.ext"] = edits };

		IReadOnlyDictionary<string, IReadOnlyList<TextEditPayload>?>? clone = WorkspaceEditPayloadCloner.CloneChangeMap(source);

		Assert.IsNotNull(clone);

		edits.Add(new TextEditPayload(new RangePayload(new PositionPayload(1, 0), new PositionPayload(1, 1)), "y"));

		source["file:///workspace/second.ext"] = null;

		Assert.HasCount(1, clone);
		IReadOnlyList<TextEditPayload>? clonedEdits = clone["file:///workspace/first.ext"];

		Assert.IsNotNull(clonedEdits);
		Assert.HasCount(1, clonedEdits);
	}

	[TestMethod]
	public void CloneHelpers_ReturnNullForNullInputs()
	{
		Assert.IsNull(WorkspaceEditPayloadCloner.CloneChangeMap(null));
		Assert.IsNull(WorkspaceEditPayloadCloner.CloneDocumentChanges(null));
		Assert.IsNull(WorkspaceEditPayloadCloner.CloneEditList(null));
		Assert.IsNull(WorkspaceEditPayloadCloner.CloneChangeAnnotations(null));
	}

	[TestMethod]
	public void CloneChangeAnnotations_ClonesMapContents()
	{
		var source = new Dictionary<string, WorkspaceEditChangeAnnotationPayload>
		{
			["rename-1"] = new("Rename symbol", NeedsConfirmation: true, Description: "Applies to every reference."),
		};

		IReadOnlyDictionary<string, WorkspaceEditChangeAnnotationPayload>? clone = WorkspaceEditPayloadCloner.CloneChangeAnnotations(source);

		Assert.IsNotNull(clone);

		source["delete-1"] = new("Delete file", NeedsConfirmation: null, Description: null);

		Assert.HasCount(1, clone);
		Assert.AreEqual("Rename symbol", clone["rename-1"].Label);
		Assert.IsTrue(clone["rename-1"].NeedsConfirmation);
		Assert.AreEqual("Applies to every reference.", clone["rename-1"].Description);
	}

	[TestMethod]
	public void CloneDocumentChanges_ClonesListContents()
	{
		List<WorkspaceDocumentChangePayload> documentChanges =
		[
			new WorkspaceDocumentChangePayload(
				textDocument: new OptionalVersionedTextDocumentIdentifier("file:///workspace/first.ext", Version: null),
				edits: null,
				kind: null,
				uri: null,
				oldUri: null,
				newUri: null
			),
		];

		IReadOnlyList<WorkspaceDocumentChangePayload>? clone = WorkspaceEditPayloadCloner.CloneDocumentChanges(documentChanges);

		Assert.IsNotNull(clone);
		Assert.HasCount(1, clone);
		Assert.AreEqual("file:///workspace/first.ext", clone[0].TextDocument?.Uri);
	}
}
