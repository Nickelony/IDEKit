using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentTextViewBaseTests
{
	[TestMethod]
	public void SavedText_BeforeTheViewOpens_IsNull()
	{
		var view = new TestTextView();
		Assert.IsNull(view.SavedText);
	}

	[TestMethod]
	public void Open_OfACleanSnapshot_ReportsItsTextAsTheSavedText()
	{
		var view = new TestTextView();
		int raised = 0;
		view.SavedTextChanged += (_, _) => raised++;

		view.Open(Snapshot("print(1)"));

		Assert.AreEqual("print(1)", Text(view.SavedText));
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void Open_OfADirtySnapshot_ReportsNoSavedText()
	{
		var view = new TestTextView();
		int raised = 0;
		view.SavedTextChanged += (_, _) => raised++;

		view.Open(Snapshot("print(1)") with { IsDirty = true });

		Assert.IsNull(view.SavedText);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Refresh_ToASnapshotWithANewPersistedVersion_ReportsTheNewSavedText()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));
		int raised = 0;
		view.SavedTextChanged += (_, _) => raised++;

		view.Refresh(Snapshot("print(2)", version: 1));

		Assert.AreEqual("print(2)", Text(view.SavedText));
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void Refresh_ToADirtySnapshot_KeepsTheSavedText()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));
		int raised = 0;
		view.SavedTextChanged += (_, _) => raised++;

		view.Refresh(Snapshot("print(2)", version: 1) with { IsDirty = true, PersistedVersion = 0 });

		Assert.AreEqual("print(1)", Text(view.SavedText));
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Refresh_ToACleanSnapshotOfTheSamePersistedVersion_RaisesNothing()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)", version: 3);
		view.Open(opened);
		int raised = 0;
		view.SavedTextChanged += (_, _) => raised++;

		view.Refresh(opened with { Version = 4 });

		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Close_ForgetsTheSavedText_AndRaisesSavedTextChanged()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));
		int raised = 0;
		view.SavedTextChanged += (_, _) => raised++;

		view.Close();

		Assert.IsNull(view.SavedText);
		Assert.AreEqual(1, raised);

		view.Close();

		Assert.AreEqual(1, raised, "A view that has no saved text reports no change.");
	}

	[TestMethod]
	public void Open_OfAnotherDocumentAfterAClose_ReportsItsOwnSavedTextEvenWithTheSamePersistedVersion()
	{
		var view = new TestTextView();
		view.Open(Snapshot("first document", key: new DocumentKey(Guid.NewGuid())));
		view.Close();
		int raised = 0;
		view.SavedTextChanged += (_, _) => raised++;

		view.Open(Snapshot("second document", key: new DocumentKey(Guid.NewGuid())));

		Assert.AreEqual("second document", Text(view.SavedText));
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void Open_OfADirtySnapshotAfterAClose_ReportsNoSavedText()
	{
		var view = new TestTextView();
		view.Open(Snapshot("first document"));
		view.Close();

		view.Open(Snapshot("second document") with { IsDirty = true });

		Assert.IsNull(view.SavedText);
	}

	[TestMethod]
	public void Refresh_ToACleanSnapshotOfAnotherDocument_ReportsItsSavedText()
	{
		var view = new TestTextView();
		view.Open(Snapshot("first document", key: new DocumentKey(Guid.NewGuid())));
		int raised = 0;
		view.SavedTextChanged += (_, _) => raised++;

		view.Refresh(Snapshot("second document", key: new DocumentKey(Guid.NewGuid())));

		Assert.AreEqual("second document", Text(view.SavedText));
		Assert.AreEqual(1, raised);
	}

	private static string? Text(ITextSnapshot? snapshot) => snapshot?.GetText(0, snapshot.TextLength);
}
