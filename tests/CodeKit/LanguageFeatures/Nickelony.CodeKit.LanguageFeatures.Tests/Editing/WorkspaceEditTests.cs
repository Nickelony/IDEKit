using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class WorkspaceEditTests
{
	[TestMethod]
	public void Constructor_NullElement_ThrowsArgumentException() => Assert.ThrowsExactly<ArgumentException>(() => new WorkspaceEdit([null!]));

	[TestMethod]
	public void ForDocument_HoldsOneStepForTheDocument()
	{
		DocumentUri uri = TestDocumentUris.Of("a.lua");
		TextEdit textEdit = new(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)), "x");

		WorkspaceEdit edit = WorkspaceEdit.ForDocument(uri, [textEdit]);

		TextDocumentEdit step = Assert.IsInstanceOfType<TextDocumentEdit>(Assert.ContainsSingle(edit.Changes));

		Assert.AreEqual(uri.ToString(), step.DocumentUri.ToString());
		Assert.AreSequenceEqual([textEdit], step.TextEdits);
		Assert.AreEqual(new WorkspaceEdit([new TextDocumentEdit(uri, [textEdit])]), edit);
		Assert.IsTrue(edit.HasChanges);
	}

	[TestMethod]
	public void ForDocument_NullArgumentsOrAnEditElement_Throw()
	{
		DocumentUri uri = TestDocumentUris.Of("a.lua");

		Assert.ThrowsExactly<ArgumentNullException>(() => WorkspaceEdit.ForDocument(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => WorkspaceEdit.ForDocument(uri, null!));
		Assert.ThrowsExactly<ArgumentException>(() => WorkspaceEdit.ForDocument(uri, [null!]));
	}

	[TestMethod]
	public void With_ResourceOperationUris_CopiesEveryOtherMember()
	{
		var annotation = new ChangeAnnotation("Rename the module");
		DocumentUri a = TestDocumentUris.Of("a.lua");
		DocumentUri b = TestDocumentUris.Of("b.lua");

		CreateFile create = new CreateFile(a) { Overwrite = true, Annotation = annotation } with { DocumentUri = b };
		DeleteFile delete = new DeleteFile(a) { Recursive = true, Annotation = annotation } with { DocumentUri = b };

		RenameFile rename = new RenameFile(a, b) { IgnoreIfExists = true, Annotation = annotation } with
		{
			NewDocumentUri = a,
			OldDocumentUri = b,
		};

		Assert.AreEqual(b.ToString(), create.DocumentUri.ToString());
		Assert.IsTrue(create.Overwrite);
		Assert.AreSame(annotation, create.Annotation);

		Assert.AreEqual(b.ToString(), delete.DocumentUri.ToString());
		Assert.IsTrue(delete.Recursive);
		Assert.AreSame(annotation, delete.Annotation);

		Assert.AreEqual(b.ToString(), rename.OldDocumentUri.ToString());
		Assert.AreEqual(a.ToString(), rename.NewDocumentUri.ToString());
		Assert.IsTrue(rename.IgnoreIfExists);
		Assert.AreSame(annotation, rename.Annotation);
	}

	[TestMethod]
	public void With_NullResourceOperationUri_Throws()
	{
		DocumentUri a = TestDocumentUris.Of("a.lua");

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new CreateFile(a) with { DocumentUri = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DeleteFile(a) with { DocumentUri = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new RenameFile(a, a) with { OldDocumentUri = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new RenameFile(a, a) with { NewDocumentUri = null! });
	}

	[TestMethod]
	public void HasChanges_EmptyDocumentList_IsFalse()
	{
		var workspaceEdit = new WorkspaceEdit([]);
		Assert.IsFalse(workspaceEdit.HasChanges);
	}

	[TestMethod]
	public void HasChanges_DocumentsWithoutEdits_IsFalse()
	{
		var workspaceEdit = new WorkspaceEdit([
			new TextDocumentEdit(TestDocumentUris.Of("a.lua"), []),
			new TextDocumentEdit(TestDocumentUris.Of("b.lua"), []),
		]);

		Assert.IsFalse(workspaceEdit.HasChanges);
	}

	[TestMethod]
	public void HasChanges_AnyDocumentWithEdits_IsTrue()
	{
		var workspaceEdit = new WorkspaceEdit([
			new TextDocumentEdit(TestDocumentUris.Of("a.lua"), []),

			new TextDocumentEdit(
				TestDocumentUris.Of("b.lua"),
				[new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)), "replacement")]
			),
		]);

		Assert.IsTrue(workspaceEdit.HasChanges);
	}

	[TestMethod]
	public void Constructor_StoresOwnedDocumentAndTextEditSnapshots()
	{
		var textEdits = new List<TextEdit> { new(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)), "replacement") };

		var documentEdits = new List<TextDocumentEdit> { new(TestDocumentUris.Of("C:\\Workspace\\test.lua"), textEdits) };

		var workspaceEdit = new WorkspaceEdit(documentEdits);

		textEdits.Clear();
		documentEdits.Clear();

		Assert.HasCount(1, workspaceEdit.DocumentEdits);
		Assert.HasCount(1, workspaceEdit.DocumentEdits[0].TextEdits);
		Assert.AreEqual("replacement", workspaceEdit.DocumentEdits[0].TextEdits[0].NewText);
	}

	[TestMethod]
	public void Equals_ValueEqualSnapshots_AreEqual()
	{
		var documentEdits = new List<TextDocumentEdit> { new(TestDocumentUris.Of("a.lua"), [new TextEdit(default, "replacement")]) };

		var first = new WorkspaceEdit(documentEdits);
		var second = new WorkspaceEdit(documentEdits);

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_IndependentlyConstructedValueEqualEdits_AreEqual()
	{
		var first = new WorkspaceEdit([new TextDocumentEdit(TestDocumentUris.Of("a.lua"), [new TextEdit(default, "replacement")])]);
		var second = new WorkspaceEdit([new TextDocumentEdit(TestDocumentUris.Of("a.lua"), [new TextEdit(default, "replacement")])]);

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_DifferentEdits_AreNotEqual()
	{
		var first = new WorkspaceEdit([new TextDocumentEdit(TestDocumentUris.Of("a.lua"), [new TextEdit(default, "replacement")])]);
		var second = new WorkspaceEdit([new TextDocumentEdit(TestDocumentUris.Of("a.lua"), [new TextEdit(default, "other")])]);

		Assert.AreNotEqual(first, second);
	}

	[TestMethod]
	public void HasChanges_OnlyNoOpEdits_IsFalse()
	{
		var workspaceEdit = new WorkspaceEdit([new TextDocumentEdit(TestDocumentUris.Of("a.lua"), [new TextEdit(default, string.Empty)])]);
		Assert.IsFalse(workspaceEdit.HasChanges);
	}

	private static DocumentUri FileUri(string name) => TestDocumentUris.Of(Path.Combine(Path.GetTempPath(), "workspace-edit-tests", name));

	[TestMethod]
	public void Changes_KeepTheOrderOfTextEditsAndFileOperations()
	{
		var create = new CreateFile(FileUri("new.lua"));
		var edit = new TextDocumentEdit(FileUri("new.lua"), [new TextEdit(default, "x")]);
		var delete = new DeleteFile(FileUri("old.lua"));

		var workspaceEdit = new WorkspaceEdit([create, edit, delete]);

		Assert.AreSequenceEqual<WorkspaceChange>([create, edit, delete], [.. workspaceEdit.Changes]);
		Assert.IsTrue(workspaceEdit.HasResourceOperations);
		Assert.AreEqual(2, workspaceEdit.Changes.OfType<ResourceOperation>().Count());
	}

	[TestMethod]
	public void DocumentEdits_ListOnlyTheTextEditsInOrder()
	{
		var first = new TextDocumentEdit(FileUri("a.lua"), [new TextEdit(default, "a")]);
		var second = new TextDocumentEdit(FileUri("b.lua"), [new TextEdit(default, "b")]);

		var workspaceEdit = new WorkspaceEdit([first, new RenameFile(FileUri("a.lua"), FileUri("c.lua")), second]);

		Assert.AreSequenceEqual([first, second], [.. workspaceEdit.DocumentEdits]);
	}

	[TestMethod]
	public void HasResourceOperations_AnEditOfTextAlone_IsFalse()
	{
		var workspaceEdit = new WorkspaceEdit([new TextDocumentEdit(FileUri("a.lua"), [new TextEdit(default, "a")])]);
		Assert.IsFalse(workspaceEdit.HasResourceOperations);
	}

	[TestMethod]
	public void HasChanges_AFileOperationAlone_IsTrue()
	{
		var workspaceEdit = new WorkspaceEdit([new CreateFile(FileUri("new.lua"))]);

		Assert.IsEmpty(workspaceEdit.DocumentEdits);
		Assert.IsTrue(workspaceEdit.HasChanges);
	}

	[TestMethod]
	public void Equals_TheSameStepsInAnotherOrder_AreNotEqual()
	{
		var create = new CreateFile(FileUri("new.lua"));
		var edit = new TextDocumentEdit(FileUri("new.lua"), [new TextEdit(default, "x")]);

		Assert.AreNotEqual(new WorkspaceEdit([create, edit]), new WorkspaceEdit([edit, create]));
	}

	[TestMethod]
	public void Equals_IndependentlyConstructedFileOperations_AreEqual()
	{
		var first = new WorkspaceEdit([
			new RenameFile(FileUri("a.lua"), FileUri("b.lua")) { Overwrite = true },
			new DeleteFile(FileUri("c.lua")) { Recursive = true },
		]);

		var second = new WorkspaceEdit([
			new RenameFile(FileUri("a.lua"), FileUri("b.lua")) { Overwrite = true },
			new DeleteFile(FileUri("c.lua")) { Recursive = true },
		]);

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_FileOperationsWithOtherOptions_AreNotEqual()
	{
		Assert.AreNotEqual(
			new WorkspaceEdit([new CreateFile(FileUri("a.lua"))]),
			new WorkspaceEdit([new CreateFile(FileUri("a.lua")) { IgnoreIfExists = true }])
		);

		Assert.AreNotEqual(
			new WorkspaceEdit([new DeleteFile(FileUri("a.lua"))]),
			new WorkspaceEdit([new DeleteFile(FileUri("a.lua")) { IgnoreIfNotExists = true }])
		);

		Assert.AreNotEqual(
			new WorkspaceEdit([new RenameFile(FileUri("a.lua"), FileUri("b.lua"))]),
			new WorkspaceEdit([new RenameFile(FileUri("a.lua"), FileUri("c.lua"))])
		);
	}

	[TestMethod]
	public void Equals_ADifferentKindOfFileOperation_IsNotEqual() =>
		Assert.AreNotEqual(new WorkspaceEdit([new CreateFile(FileUri("a.lua"))]), new WorkspaceEdit([new DeleteFile(FileUri("a.lua"))]));

	[TestMethod]
	public void FileOperations_RejectAMissingUri()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new CreateFile(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DeleteFile(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new RenameFile(null!, FileUri("b.lua")));
		Assert.ThrowsExactly<ArgumentNullException>(() => new RenameFile(FileUri("a.lua"), null!));
	}

	[TestMethod]
	public void HasChanges_DeletionEdit_IsTrue()
	{
		var workspaceEdit = new WorkspaceEdit([
			new TextDocumentEdit(
				TestDocumentUris.Of("a.lua"),
				[new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 3)), string.Empty)]
			),
		]);

		Assert.IsTrue(workspaceEdit.HasChanges);
	}
}
