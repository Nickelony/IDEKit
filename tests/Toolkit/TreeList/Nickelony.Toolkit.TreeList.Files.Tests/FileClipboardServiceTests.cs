namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileClipboardServiceTests
{
	private readonly FakeFileClipboard _clipboard = new();

	private FileClipboardService CreateService(FileTreeTestHost host) => new(host.Service, host.Source, _clipboard);

	[TestMethod]
	public async Task CopyAsync_PutsThePathsOnTheClipboardAsACopy()
	{
		using FileTreeTestHost host = new();
		FileClipboardService service = CreateService(host);

		await service.CopyAsync([host.Tree.PathOf("a.txt"), host.Tree.PathOf("b.txt")], CancellationToken.None);

		Assert.IsNotNull(_clipboard.Content);
		Assert.IsFalse(_clipboard.Content.IsCut);

		Assert.AreSequenceEqual([host.Tree.PathOf("a.txt"), host.Tree.PathOf("b.txt")], [.. _clipboard.Content.FilePaths]);
	}

	[TestMethod]
	public async Task CutAsync_MarksThePathsToMove_AndLeavesTheRootFolderOut()
	{
		using FileTreeTestHost host = new();
		FileClipboardService service = CreateService(host);

		await service.CutAsync([host.Tree.Root, host.Tree.PathOf("a.txt")], CancellationToken.None);

		Assert.IsNotNull(_clipboard.Content);
		Assert.IsTrue(_clipboard.Content.IsCut);

		Assert.AreSequenceEqual([host.Tree.PathOf("a.txt")], [.. _clipboard.Content.FilePaths]);
	}

	[TestMethod]
	public async Task CutAsync_OfOnlyTheRootFolder_PutsNothingOnTheClipboard()
	{
		using FileTreeTestHost host = new();
		FileClipboardService service = CreateService(host);

		await service.CutAsync([host.Tree.Root], CancellationToken.None);

		Assert.IsNull(_clipboard.Content);
	}

	[TestMethod]
	public async Task PasteAsync_OfACopy_CopiesIntoTheFolderAndKeepsTheOriginalAndTheClipboard()
	{
		using FileTreeTestHost host = new();

		string file = host.Tree.AddFile("a.txt", length: 3);
		string folder = host.Tree.AddFolder("target");

		FileClipboardService service = CreateService(host);

		await service.CopyAsync([file], CancellationToken.None);
		FileOperationResult? result = await service.PasteAsync(folder, CancellationToken.None);

		Assert.IsNotNull(result);
		Assert.IsTrue(result.Succeeded);

		Assert.AreSequenceEqual([host.Tree.PathOf("target/a.txt")], [.. result.CreatedPaths]);
		Assert.AreSequenceEqual(["a.txt", "target", "target/a.txt"], [.. host.Tree.Paths()]);

		Assert.IsNotNull(_clipboard.Content);
	}

	[TestMethod]
	public async Task PasteAsync_OfACut_MovesTheItemsEmptiesTheClipboardAndUndoMovesThemBack()
	{
		using FileTreeTestHost host = new();

		string file = host.Tree.AddFile("a.txt");
		string folder = host.Tree.AddFolder("target");

		FileClipboardService service = CreateService(host);

		await service.CutAsync([file], CancellationToken.None);
		FileOperationResult? result = await service.PasteAsync(folder, CancellationToken.None);

		Assert.IsTrue(result?.Succeeded);
		Assert.AreSequenceEqual(["target", "target/a.txt"], [.. host.Tree.Paths()]);

		Assert.IsNull(_clipboard.Content);
		Assert.AreEqual(1, _clipboard.ClearCount);

		UndoResult undo = await host.Service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreSequenceEqual(["a.txt", "target"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task PasteAsync_OfItsOwnCutOnASystemWithNoCutFlag_StillMoves()
	{
		FakeFileClipboard noFlag = new() { CarriesCutFlag = false };

		using FileTreeTestHost host = new();

		string file = host.Tree.AddFile("a.txt");
		string folder = host.Tree.AddFolder("target");

		FileClipboardService service = new(host.Service, host.Source, noFlag);

		await service.CutAsync([file], CancellationToken.None);

		Assert.IsFalse(noFlag.Content?.IsCut);

		FileOperationResult? result = await service.PasteAsync(folder, CancellationToken.None);

		Assert.IsTrue(result?.Succeeded);
		Assert.AreSequenceEqual(["target", "target/a.txt"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task PasteAsync_OfFilesAnotherApplicationPutThereAfterTheCut_CopiesThem()
	{
		FakeFileClipboard noFlag = new() { CarriesCutFlag = false };

		using FileTreeTestHost host = new();

		string cut = host.Tree.AddFile("a.txt");
		string other = host.Tree.AddFile("outside/b.txt");
		string folder = host.Tree.AddFolder("target");

		FileClipboardService service = new(host.Service, host.Source, noFlag);

		await service.CutAsync([cut], CancellationToken.None);
		noFlag.Content = new FileClipboardSnapshot([other], IsCut: false);
		_ = await service.PasteAsync(folder, CancellationToken.None);

		Assert.AreSequenceEqual(["a.txt", "outside", "outside/b.txt", "target", "target/b.txt"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task PasteAsync_OntoAFile_GoesToTheFolderOfThatFile()
	{
		using FileTreeTestHost host = new();

		string file = host.Tree.AddFile("a.txt");
		string neighbor = host.Tree.AddFile("src/b.txt");

		FileClipboardService service = CreateService(host);

		await service.CutAsync([file], CancellationToken.None);
		FileOperationResult? result = await service.PasteAsync(neighbor, CancellationToken.None);

		Assert.IsTrue(result?.Succeeded);
		Assert.AreSequenceEqual(["src", "src/a.txt", "src/b.txt"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task PasteAsync_WithNoCurrentItem_GoesToTheRootFolder()
	{
		using FileTreeTestHost host = new();

		string file = host.Tree.AddFile("src/a.txt");
		FileClipboardService service = CreateService(host);

		await service.CopyAsync([file], CancellationToken.None);
		FileOperationResult? result = await service.PasteAsync(targetPath: null, CancellationToken.None);

		Assert.IsTrue(result?.Succeeded);
		Assert.AreSequenceEqual(["a.txt", "src", "src/a.txt"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task PasteAsync_OfFilesFromAnotherApplication_CopiesThemIn_AndMovesThemWhenTheyWereCut()
	{
		using FileTreeTestHost host = new();

		string copied = host.Tree.AddFile("outside/copied.txt");
		string cut = host.Tree.AddFile("outside/cut.txt");
		string folder = host.Tree.AddFolder("target");

		FileClipboardService service = CreateService(host);

		_clipboard.Content = new FileClipboardSnapshot([copied], IsCut: false);
		_ = await service.PasteAsync(folder, CancellationToken.None);

		_clipboard.Content = new FileClipboardSnapshot([cut], IsCut: true);
		_ = await service.PasteAsync(folder, CancellationToken.None);

		Assert.AreSequenceEqual(["outside", "outside/copied.txt", "target", "target/copied.txt", "target/cut.txt"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	[DataRow(FileConflictPolicy.Overwrite, 4)]
	[DataRow(FileConflictPolicy.KeepBoth, 1)]
	[DataRow(FileConflictPolicy.Cancel, 1)]
	public async Task PasteAsync_OntoAnExistingName_AsksTheResolverOnceAndFollowsTheAnswer(FileConflictPolicy answer, long expectedLength)
	{
		ScriptedConflictResolver resolver = new(answer);
		using FileTreeTestHost host = new(resolver: resolver);
		string file = host.Tree.AddFile("a.txt", length: 4);
		_ = host.Tree.AddFile("target/a.txt", length: 1);
		FileClipboardService service = CreateService(host);

		await service.CopyAsync([file], CancellationToken.None);
		_ = await service.PasteAsync(host.Tree.PathOf("target"), CancellationToken.None);

		Assert.HasCount(1, resolver.Asked);
		Assert.AreEqual(expectedLength, host.Tree.GetFileLength(host.Tree.PathOf("target/a.txt")));
		Assert.AreEqual(answer == FileConflictPolicy.KeepBoth, host.Tree.Paths().Contains("target/a copy.txt"));
	}

	[TestMethod]
	public async Task PasteAsync_OfACopyIntoItsOwnFolder_KeepsBothUnderANewName()
	{
		using FileTreeTestHost host = new();

		string file = host.Tree.AddFile("a.txt");
		FileClipboardService service = CreateService(host);

		await service.CopyAsync([file], CancellationToken.None);
		FileOperationResult? result = await service.PasteAsync(file, CancellationToken.None);

		Assert.IsTrue(result?.Succeeded);
		Assert.AreSequenceEqual(["a copy.txt", "a.txt"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task PasteAsync_OfACutIntoItsOwnFolder_ChangesNothingAndKeepsTheCut()
	{
		using FileTreeTestHost host = new();

		string file = host.Tree.AddFile("a.txt");
		FileClipboardService service = CreateService(host);

		await service.CutAsync([file], CancellationToken.None);
		FileOperationResult? result = await service.PasteAsync(file, CancellationToken.None);

		Assert.IsTrue(result?.Succeeded);
		Assert.IsNotNull(_clipboard.Content);
		Assert.AreEqual(0, host.Service.History.UndoDescriptions.Count);
	}

	[TestMethod]
	public async Task PasteAsync_OfACutFolderIntoItself_IsRefusedAndKeepsTheCut()
	{
		using FileTreeTestHost host = new();

		string folder = host.Tree.AddFolder("src");
		string inner = host.Tree.AddFolder("src/inner");

		FileClipboardService service = CreateService(host);

		await service.CutAsync([folder], CancellationToken.None);
		FileOperationResult? result = await service.PasteAsync(inner, CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Refused, result?.Outcome);
		Assert.IsNotNull(_clipboard.Content);

		Assert.AreSequenceEqual(["src", "src/inner"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task PasteAsync_OfPathsThatAreGone_FailsWithTheReasonAndKeepsTheCut()
	{
		using FileTreeTestHost host = new();

		string folder = host.Tree.AddFolder("target");
		FileClipboardService service = CreateService(host);

		_clipboard.Content = new FileClipboardSnapshot([host.Tree.PathOf("gone.txt")], IsCut: true);
		FileOperationResult? result = await service.PasteAsync(folder, CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Failed, result?.Outcome);
		Assert.IsNotNull(_clipboard.Content);
	}

	[TestMethod]
	public async Task PasteAsync_OfACut_EmptiesTheClipboardWithoutTheTokenOfThePaste()
	{
		using FileTreeTestHost host = new();
		using CancellationTokenSource cancel = new();

		string file = host.Tree.AddFile("a.txt");
		string folder = host.Tree.AddFolder("target");

		FileClipboardService service = CreateService(host);

		await service.CutAsync([file], CancellationToken.None);
		_ = await service.PasteAsync(folder, cancel.Token);

		CancellationToken clear = Assert.ContainsSingle(_clipboard.ClearTokens);

		Assert.IsFalse(clear.CanBeCanceled, "A cancel after the move must not stop the clipboard from emptying.");
	}

	[TestMethod]
	public async Task PasteAsync_OfACut_WhenTheClipboardCannotBeEmptied_StillReturnsTheResultOfTheMove()
	{
		using FileTreeTestHost host = new();

		string file = host.Tree.AddFile("a.txt");
		string folder = host.Tree.AddFolder("target");

		FileClipboardService service = CreateService(host);

		await service.CutAsync([file], CancellationToken.None);

		_clipboard.ClearFailure = new IOException("The clipboard is held by another application.");

		FileOperationResult? result = await service.PasteAsync(folder, CancellationToken.None);

		Assert.IsTrue(result?.Succeeded);
		Assert.AreSequenceEqual(["target", "target/a.txt"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task PasteAsync_WhenTheClipboardCannotBeRead_Throws_AndMovesNothing()
	{
		using FileTreeTestHost host = new();

		string file = host.Tree.AddFile("a.txt");
		string folder = host.Tree.AddFolder("target");

		FileClipboardService service = CreateService(host);

		await service.CutAsync([file], CancellationToken.None);

		_clipboard.GetFailure = new IOException("The clipboard is held by another application.");

		await Assert.ThrowsExactlyAsync<IOException>(() => service.PasteAsync(folder, CancellationToken.None));

		Assert.AreSequenceEqual(["a.txt", "target"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task PasteAsync_WithNoFilesOnTheClipboard_DoesNothing()
	{
		using FileTreeTestHost host = new();
		FileClipboardService service = CreateService(host);

		FileOperationResult? empty = await service.PasteAsync(targetPath: null, CancellationToken.None);

		_clipboard.Content = new FileClipboardSnapshot([], IsCut: false);
		FileOperationResult? noPaths = await service.PasteAsync(targetPath: null, CancellationToken.None);

		Assert.IsNull(empty);
		Assert.IsNull(noPaths);
	}

	[TestMethod]
	public async Task PasteAsync_NeverAsksTheMoveQuestion()
	{
		int questions = 0;

		using FileTreeTestHost host = new(
			confirmMoveAsync: (_, _) =>
			{
				questions++;
				return Task.FromResult(false);
			}
		);

		string file = host.Tree.AddFile("a.txt");
		string folder = host.Tree.AddFolder("target");

		FileClipboardService service = CreateService(host);

		await service.CutAsync([file], CancellationToken.None);
		_ = await service.PasteAsync(folder, CancellationToken.None);

		Assert.AreEqual(0, questions);
		Assert.AreSequenceEqual(["target", "target/a.txt"], [.. host.Tree.Paths()]);
	}
}
