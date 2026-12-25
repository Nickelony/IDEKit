using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task PathMoved_TellsOfARenameAndAFolderRenameBeforeTheDocumentsFollow_AndOfNoSaveAs()
	{
		await using var fixture = new CoordinatorTestHost();
		string renamedPath = Path.Combine(fixture.FolderPath, "renamed.txt");
		string savedAsPath = Path.Combine(fixture.FolderPath, "folder", "copy.txt");
		string movedFolder = Path.Combine(fixture.FolderPath, "moved");

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		List<string> changes = RecordChanges(fixture.Coordinator);

		fixture.Coordinator.PathMoved += (_, move) =>
			changes.Add($"Moved {Path.GetFileName(move.OldPath)} to {Path.GetFileName(move.NewPath)}{(move.IsFolder ? " as a folder" : string.Empty)}");

		DocumentSnapshot renamed = (
			await fixture.Coordinator.RenameAsync(new DocumentRenameRequest(opened.Identity, opened.OnDiskStamp, renamedPath))
		).StoreResult.Snapshot!;

		_ = Directory.CreateDirectory(Path.GetDirectoryName(savedAsPath)!);

		DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> saved = await fixture.Coordinator.SaveAsAsync(
			new DocumentSaveAsRequest(renamed.Identity, renamed.OnDiskStamp, savedAsPath)
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.StoreResult.Outcome);

		_ = await fixture.Coordinator.RenameFolderAsync(new DocumentFolderRenameRequest(Path.GetDirectoryName(savedAsPath)!, movedFolder));

		Assert.AreSequenceEqual(
			[
				"Moved document.txt to renamed.txt",
				"Renamed renamed.txt from document.txt: initial",
				"Renamed copy.txt from renamed.txt: initial",
				"Moved folder to moved as a folder",
				"Renamed copy.txt from copy.txt: initial",
			],
			changes
		);
	}

	[TestMethod]
	public async Task ReportMove_WithAHandlerThatThrows_ReachesTheNextHandlerAndPostsTheFault()
	{
		await using var fixture = new CoordinatorTestHost();
		var fault = new InvalidOperationException("The handler failed.");
		List<PathMovedEventArgs> moves = [];

		fixture.Coordinator.PathMoved += (_, _) => throw fault;
		fixture.Coordinator.PathMoved += (_, move) => moves.Add(move);
		fixture.Coordinator.ReportMove("/old", "/new", isFolder: false);

		Assert.AreEqual("/new", moves.Single().NewPath);
		Assert.AreSame(fault, Assert.ThrowsExactly<InvalidOperationException>(fixture.Posted.Single()));
	}
}
