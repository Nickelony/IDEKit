namespace Nickelony.Toolkit.FileEnumeration.Tests;

[TestClass]
public sealed class FileTreeEntryFilterTests
{
	[TestMethod]
	public void GetVisibility_GivesTheRuleTheEntryAndItsPathBelowTheRoot()
	{
		FileTreeEntry? seenEntry = null;
		string? seenPath = null;

		var filter = new FileTreeEntryFilter(
			(entry, relativePath) =>
			{
				seenEntry = entry;
				seenPath = relativePath;

				return FileTreeEntryVisibility.Dimmed;
			}
		);

		var given = new FileTreeEntry("/root/src/a.cs", "a.cs", IsDirectory: false) { Attributes = FileAttributes.Hidden };

		Assert.AreEqual(FileTreeEntryVisibility.Dimmed, filter.GetVisibility(given, "src/a.cs"));
		Assert.AreEqual(given, seenEntry);
		Assert.AreEqual("src/a.cs", seenPath);
	}

	[TestMethod]
	public void Invalidate_RaisesChangedOnceForTheFilterAndOnTheCallingThread()
	{
		var filter = new FileTreeEntryFilter((_, _) => FileTreeEntryVisibility.Shown);
		var raised = new List<(object? Sender, int ThreadId)>();

		filter.Changed += (sender, _) => raised.Add((sender, Environment.CurrentManagedThreadId));

		filter.Invalidate();

		Assert.HasCount(1, raised);
		Assert.AreSame(filter, raised[0].Sender);
		Assert.AreEqual(Environment.CurrentManagedThreadId, raised[0].ThreadId);
	}

	[TestMethod]
	public void Invalidate_WithNoHandler_DoesNothing() => new FileTreeEntryFilter((_, _) => FileTreeEntryVisibility.Shown).Invalidate();

	[TestMethod]
	public void ARuleThatReadsStateOfTheHost_AnswersWithTheStateAtTheCall()
	{
		bool hidesNotes = true;

		var filter = new FileTreeEntryFilter(
			(entry, _) => hidesNotes && entry.Name == "notes.txt" ? FileTreeEntryVisibility.Hidden : FileTreeEntryVisibility.Shown
		);

		var notes = new FileTreeEntry("/root/notes.txt", "notes.txt", IsDirectory: false);

		Assert.AreEqual(FileTreeEntryVisibility.Hidden, filter.GetVisibility(notes, "notes.txt"));

		hidesNotes = false;
		filter.Invalidate();

		Assert.AreEqual(FileTreeEntryVisibility.Shown, filter.GetVisibility(notes, "notes.txt"));
	}

	[TestMethod]
	public void TheArguments_AreChecked()
	{
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => new FileTreeEntryFilter(null!));

		var filter = new FileTreeEntryFilter((_, _) => FileTreeEntryVisibility.Shown);

		_ = Assert.ThrowsExactly<ArgumentNullException>(() => filter.GetVisibility(new FileTreeEntry("/root/a", "a", IsDirectory: false), null!));
	}
}
