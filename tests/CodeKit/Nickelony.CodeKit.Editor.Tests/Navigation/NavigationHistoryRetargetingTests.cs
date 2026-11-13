using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Editor.Tests.NavigationHistoryTestHost;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class NavigationHistoryRetargetingTests
{
	private static readonly DocumentIdentityPolicy s_caseSensitive = new() { FileDefault = LocalPathComparisonPolicy.CaseSensitive };

	private static DocumentUri FileUri(params string[] parts) =>
		DocumentUri.FromLocalPath(Path.Combine([Folder, .. parts]));

	[TestMethod]
	public void HandleDocumentRenamed_RetargetsTheBackAndForwardPlaces()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri renamed = FileUri("renamed.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 60);
		host.MoveTo(a, 120);

		host.GoBack(At(a, 120));

		host.Rename(a, renamed);

		Assert.AreEqual(At(renamed, 5), host.GoBack(At(renamed, 60)));
		Assert.AreEqual(At(renamed, 60), host.GoForward(At(renamed, 5)));
		Assert.AreEqual(At(renamed, 120), host.GoForward(At(renamed, 60)));
	}

	[TestMethod]
	public void HandleDocumentRenamed_RetargetsTheEditPlaces()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri renamed = FileUri("renamed.lua");

		host.Edit(a, 30);
		host.Rename(a, renamed);

		Assert.AreEqual(renamed, host.GoToLastEdit(AtOffset(renamed, 150 * LineWidth))?.DocumentUri);
	}

	[TestMethod]
	public void HandleDocumentRenamed_RetargetsTheCaretPlace()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri renamed = FileUri("renamed.lua");

		host.MoveTo(a, 5);
		host.Rename(a, renamed);

		// The caret is still in the document, and a near move in it takes the place along instead of recording a move from a document
		// that is gone.
		host.MoveTo(renamed, 8);

		Assert.IsFalse(host.History.CanGoBack);
	}

	[TestMethod]
	public void HandleDocumentRenamed_AnUntitledDocumentSavedToAFile_KeepsItsPlaces()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri untitled = host.OpenUntitled("Untitled-1");
		DocumentUri saved = FileUri("saved.lua");
		DocumentUri other = host.Open("other.lua");

		host.MoveTo(untitled, 30);
		host.MoveTo(other, 5);

		host.Rename(untitled, saved);

		Assert.AreEqual(At(saved, 30), host.GoBack(At(other, 5)));
	}

	[TestMethod]
	public void HandleDocumentRenamed_LeavesTheOtherDocumentsAlone()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.MoveTo(a, 5);
		host.MoveTo(b, 5);
		host.MoveTo(b, 60);

		host.Rename(a, FileUri("renamed.lua"));

		Assert.AreEqual(At(b, 5), host.GoBack(At(b, 60)));
	}

	[TestMethod]
	public void HandleDirectoryRenamed_RetargetsTheDocumentsBelowTheDirectory()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri x = host.Open(Path.Combine("src", "x.lua"));
		DocumentUri y = host.Open(Path.Combine("src", "sub", "y.lua"));
		DocumentUri z = host.Open("z.lua");

		host.MoveTo(x, 5);
		host.MoveTo(y, 5);
		host.MoveTo(z, 5);

		host.History.HandleDirectoryRenamed(Path.Combine(Folder, "src"), Path.Combine(Folder, "lib"));

		Assert.AreEqual(At(FileUri("lib", "sub", "y.lua"), 5), host.GoBack(At(z, 5)));
		Assert.AreEqual(At(FileUri("lib", "x.lua"), 5), host.GoBack(At(FileUri("lib", "sub", "y.lua"), 5)));
	}

	[TestMethod]
	public void HandleDirectoryRenamed_LeavesASiblingThatSharesTheNamePrefix()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri sibling = host.Open(Path.Combine("src2", "x.lua"));
		DocumentUri z = host.Open("z.lua");

		host.MoveTo(sibling, 5);
		host.MoveTo(z, 5);

		host.History.HandleDirectoryRenamed(Path.Combine(Folder, "src"), Path.Combine(Folder, "lib"));

		Assert.AreEqual(At(sibling, 5), host.GoBack(At(z, 5)));
	}

	[TestMethod]
	public void HandleDirectoryRenamed_FollowsTheCaseRuleOfThePolicy()
	{
		var host = new NavigationHistoryTestHost(new NavigationHistoryOptions { IdentityPolicy = s_caseSensitive });

		DocumentUri upper = host.Open(Path.Combine("SRC", "x.lua"));
		DocumentUri z = host.Open("z.lua");

		host.MoveTo(upper, 5);
		host.MoveTo(z, 5);

		host.History.HandleDirectoryRenamed(Path.Combine(Folder, "src"), Path.Combine(Folder, "lib"));

		// On a case-sensitive volume, SRC is not src.
		Assert.AreEqual(At(upper, 5), host.GoBack(At(z, 5)));
	}

	[TestMethod]
	public void HandleDocumentDeleted_DropsItsPlacesAndKeepsTheRestOfTheStack()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");
		DocumentUri c = host.Open("c.lua");
		DocumentUri d = host.Open("d.lua");

		host.MoveTo(a, 5);
		host.MoveTo(b, 5);
		host.MoveTo(c, 5);
		host.MoveTo(d, 5);

		host.History.HandleDocumentDeleted(b);

		List<NavigationLocation> places = host.GoBackToTheEnd(At(d, 5));

		CollectionAssert.AreEqual(new[] { At(c, 5), At(a, 5) }, places);
	}

	[TestMethod]
	public void HandleDocumentDeleted_DropsItsPlacesFromTheForwardAndEditLists()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.MoveTo(a, 5);
		host.MoveTo(b, 5);

		host.Edit(b, 30);
		host.Edit(a, 30);

		host.GoBack(At(b, 5));

		host.History.HandleDocumentDeleted(b);

		Assert.IsFalse(host.History.CanGoForward);
		Assert.AreEqual(a, host.GoToLastEdit(At(a, 150))?.DocumentUri);
		Assert.IsNull(host.GoToLastEdit(At(a, 150)));
	}

	[TestMethod]
	public void HandleDocumentDeleted_TheEditCursorStaysOnTheEditThatItFollowed()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.Edit(a, 30);
		host.Edit(b, 30);
		host.Edit(a, 90);

		host.GoToLastEdit(At(a, 190));
		host.History.HandleDocumentDeleted(b);

		// The step stood on the newest edit; the older place of a is the only one left below it.
		Assert.AreEqual(AtOffset(a, 30 * LineWidth + 1), host.GoToLastEdit(At(a, 190)));
		Assert.IsNull(host.GoToLastEdit(At(a, 190)));
		Assert.IsTrue(host.History.CanGoToNextEdit);
	}

	[TestMethod]
	public void HandleDocumentDeleted_TheCaretPlaceOfTheDocumentIsNoLongerAStart()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 60);
		host.MoveTo(b, 5);

		host.History.HandleDocumentDeleted(b);
		host.MoveTo(a, 120);

		// The caret was in the deleted document, so the move out of it leaves no place of that document behind.
		List<NavigationLocation> places = host.GoBackToTheEnd(At(a, 120));

		CollectionAssert.AreEqual(new[] { At(a, 60), At(a, 5) }, places);
	}

	[TestMethod]
	public void Back_AfterTheDocumentOfTheTargetCouldNotBeOpened_ReachesTheNextPlace()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");
		DocumentUri c = host.Open("c.lua");

		host.MoveTo(a, 5);
		host.MoveTo(b, 5);
		host.MoveTo(c, 5);

		// The host cannot open b: it ends the step, drops the places of b, and begins again.
		using (NavigationStep? step = host.History.BeginBack(At(c, 5)))
			Assert.AreEqual(b, step?.Target?.DocumentUri);

		host.History.HandleDocumentDeleted(b);

		Assert.IsFalse(host.History.CanGoForward);
		Assert.AreEqual(At(a, 5), host.GoBack(At(c, 5)));
	}

	[TestMethod]
	public void HandleDocumentDeleted_AnUntitledDocumentThatClosed_DropsItsPlaces()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri untitled = host.OpenUntitled("Untitled-1");
		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.MoveTo(untitled, 30);
		host.MoveTo(a, 5);
		host.MoveTo(b, 5);

		host.History.HandleDocumentDeleted(untitled);

		Assert.AreEqual(At(a, 5), host.GoBack(At(b, 5)));
		Assert.IsNull(host.GoBack(At(a, 5)));
	}

	[TestMethod]
	public void HandleDirectoryDeleted_DropsTheDocumentsBelowTheDirectoryOnly()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri x = host.Open(Path.Combine("src", "x.lua"));
		DocumentUri y = host.Open(Path.Combine("src", "sub", "y.lua"));
		DocumentUri sibling = host.Open(Path.Combine("src2", "w.lua"));
		DocumentUri z = host.Open("z.lua");

		host.MoveTo(x, 5);
		host.MoveTo(y, 5);
		host.MoveTo(sibling, 5);
		host.MoveTo(z, 5);

		host.History.HandleDirectoryDeleted(Path.Combine(Folder, "src"));

		List<NavigationLocation> places = host.GoBackToTheEnd(At(z, 5));

		CollectionAssert.AreEqual(new[] { At(sibling, 5) }, places);
	}

	[TestMethod]
	public void HandleDocumentDeleted_UntitledDocumentsAreNotUnderADirectory()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri untitled = host.OpenUntitled("Untitled-1");
		DocumentUri z = host.Open("z.lua");

		host.MoveTo(untitled, 30);
		host.MoveTo(z, 5);

		host.History.HandleDirectoryDeleted(Folder);
		host.History.HandleDirectoryRenamed(Folder, Path.Combine(Path.GetTempPath(), "moved"));

		Assert.AreEqual(At(untitled, 30), host.GoBack(At(z, 5)));
	}

	[TestMethod]
	public void Handle_WithNullArguments_Throws()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		Assert.Throws<ArgumentNullException>(() => host.History.HandleTextChanged(documentUri: null!, new TextChange(0, 0, 1)));
		Assert.Throws<ArgumentNullException>(() => host.History.HandleDocumentRenamed(oldDocumentUri: null!, a));
		Assert.Throws<ArgumentNullException>(() => host.History.HandleDocumentRenamed(a, newDocumentUri: null!));
		Assert.Throws<ArgumentNullException>(() => host.History.HandleDocumentDeleted(documentUri: null!));
		Assert.Throws<ArgumentNullException>(() => host.History.HandleDirectoryRenamed(sourceDirectoryPath: null!, Folder));
		Assert.Throws<ArgumentNullException>(() => host.History.HandleDirectoryRenamed(Folder, destinationDirectoryPath: null!));
		Assert.Throws<ArgumentNullException>(() => host.History.HandleDirectoryDeleted(directoryPath: null!));
	}
}
