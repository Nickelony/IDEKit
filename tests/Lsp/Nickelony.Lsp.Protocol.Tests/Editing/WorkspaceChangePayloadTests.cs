namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class WorkspaceChangePayloadTests
{
	private static readonly WorkspaceResourceOperationOptionsPayload s_options = new(Overwrite: true);

	private static WorkspaceDocumentChangePayload Entry(
		OptionalVersionedTextDocumentIdentifier? textDocument = null,
		IReadOnlyList<TextEditPayload>? edits = null,
		string? kind = null,
		string? uri = null,
		string? oldUri = null,
		string? newUri = null
	)
	{
		return new(textDocument, edits, kind, uri, oldUri, newUri, options: s_options);
	}

	[TestMethod]
	public void ToTypedChange_OfATextDocumentEdit_ReturnsTheDocumentAndItsEdits()
	{
		var document = new OptionalVersionedTextDocumentIdentifier("file:///a.ext", 3);
		IReadOnlyList<TextEditPayload> edits = [new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)), "x")];

		WorkspaceChangePayload? change = Entry(document, edits).ToTypedChange();

		Assert.IsInstanceOfType<TextDocumentEditPayload>(change);
		Assert.AreEqual(document, ((TextDocumentEditPayload)change).TextDocument);
		Assert.AreSequenceEqual(edits, ((TextDocumentEditPayload)change).Edits);
	}

	[TestMethod]
	public void ToTypedChange_OfACreate_ReturnsTheUriAndTheOptions() =>
		Assert.AreEqual(new CreateFilePayload("file:///new.ext", s_options), Entry(kind: "create", uri: "file:///new.ext").ToTypedChange());

	[TestMethod]
	public void ToTypedChange_OfARename_ReturnsBothUris()
	{
		Assert.AreEqual(
			new RenameFilePayload("file:///old.ext", "file:///new.ext", s_options),
			Entry(kind: "rename", oldUri: "file:///old.ext", newUri: "file:///new.ext").ToTypedChange()
		);
	}

	[TestMethod]
	public void ToTypedChange_OfADelete_ReturnsTheUri() =>
		Assert.AreEqual(new DeleteFilePayload("file:///gone.ext", s_options), Entry(kind: "delete", uri: "file:///gone.ext").ToTypedChange());

	[TestMethod]
	public void ToTypedChange_OfAnEntryThatLacksAMemberOfItsShape_ReturnsNull()
	{
		Assert.IsNull(Entry(kind: "create").ToTypedChange());
		Assert.IsNull(Entry(kind: "rename", oldUri: "file:///old.ext").ToTypedChange());
		Assert.IsNull(Entry(kind: "delete").ToTypedChange());
		Assert.IsNull(Entry(new OptionalVersionedTextDocumentIdentifier("file:///a.ext", null)).ToTypedChange());
		Assert.IsNull(Entry().ToTypedChange());
	}

	[TestMethod]
	public void ToTypedChange_OfAnUnknownKind_ReturnsNull() => Assert.IsNull(Entry(kind: "copy", uri: "file:///a.ext").ToTypedChange());
}
