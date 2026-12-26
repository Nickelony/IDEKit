using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.FileOperations.Tests;

/// <summary>
/// Covers that a command which edits files and moves, copies, creates or deletes them undoes and redoes as one step: the
/// checks of all its entries run before the first one does, so each has to know what the others will leave.
/// </summary>
[TestClass]
public sealed class DocumentGroupUndoTests
{
	private const string TrashFolder = ".trash";

	private static readonly Change[] s_changes =
	[
		new("edit a", run => run.EditAsync(run.Insert("a.txt"))),
		new("edit b", run => run.EditAsync(run.Insert("b.txt"))),
		new("edit d/a", run => run.EditAsync(run.Insert("d/a.txt"))),
		new("edit d/b", run => run.EditAsync(run.Insert("d/b.txt"))),
		new("edit c/d/a", run => run.EditAsync(run.Insert("c/d/a.txt"))),
		new("edit that creates b", run => run.EditAsync(new CreateFile(run.UriOf("b.txt")))),
		new("edit that deletes a", run => run.EditAsync(new DeleteFile(run.UriOf("a.txt")))),
		new("edit that renames a to b", run => run.EditAsync(new RenameFile(run.UriOf("a.txt"), run.UriOf("b.txt")))),
		new("edit that renames a to d/a", run => run.EditAsync(new RenameFile(run.UriOf("a.txt"), run.UriOf("d/a.txt")))),
		new("edit that creates e/a", run => run.EditAsync(new CreateFile(run.UriOf("e/a.txt")) { Overwrite = true })),
		new("edit that renames d to e", run => run.EditAsync(new RenameFile(run.UriOf("d"), run.UriOf("e")))),
		new("edit that moves d/a over a", run => run.EditAsync(new RenameFile(run.UriOf("d/a.txt"), run.UriOf("a.txt")) { Overwrite = true })),
		new("create b", run => run.RunAsync(files => files.CreateAsync(run.Folder, "b.txt", isFolder: false))),
		new("rename a to b", run => run.RunAsync(files => files.RenameAsync(run.PathOf("a.txt"), "b.txt"))),
		new("rename b to a", run => run.RunAsync(files => files.RenameAsync(run.PathOf("b.txt"), "a.txt"))),
		new("rename d to e", run => run.RunAsync(files => files.RenameAsync(run.PathOf("d"), "e"))),
		new("copy b to d", run => run.RunAsync(files => files.TransferAsync([run.PathOf("b.txt")], run.PathOf("d"), FileTransferMode.Copy))),
		new("move d/a to the root", run => run.RunAsync(files => files.TransferAsync([run.PathOf("d/a.txt")], run.Folder, FileTransferMode.Move))),
		new("copy d to c", run => run.RunAsync(files => files.TransferAsync([run.PathOf("d")], run.PathOf("c"), FileTransferMode.Copy))),
		new("delete a", run => run.RunAsync(files => files.DeleteAsync([run.PathOf("a.txt")]))),
		new("delete b", run => run.RunAsync(files => files.DeleteAsync([run.PathOf("b.txt")]))),
		new("delete d", run => run.RunAsync(files => files.DeleteAsync([run.PathOf("d")]))),
	];

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[DataRow(false, false)]
	[DataRow(false, true)]
	[DataRow(true, true)]
	public async Task EveryCommandOfTwoChanges_UndoesAndRedoes(bool isOpen, bool tellsTrash)
	{
		List<string> failures = [];
		int applied = 0;

		foreach (Change first in s_changes)
		{
			foreach (Change second in s_changes)
			{
				await using Run run = new(isOpen, tellsTrash);

				if (!await run.ApplyAsync(first, second))
					continue;

				applied++;

				if (await run.UndoAndRedoAsync(TestContext.CancellationToken) is { } failure)
					failures.Add($"{first.Name}, {second.Name}: {failure}");
			}
		}

		Assert.IsEmpty(failures, $"{failures.Count} of {applied} commands failed, such as\n{string.Join('\n', failures.Take(20))}");
		Assert.IsGreaterThan(100, applied);
	}

	[TestMethod]
	[DataRow("delete d", "edit that renames a to d/a", "delete d")]
	[DataRow("rename d to e", "edit that renames a to d/a", "delete d")]
	[DataRow("edit that deletes a", "move d/a to the root", "delete a")]
	[DataRow("edit a", "edit that moves d/a over a", "delete a")]
	public async Task ACommandThatFillsAndDeletesAPlaceAgain_UndoesAndRedoes(string first, string second, string third)
	{
		foreach (bool tellsTrash in new[] { false, true })
		{
			await using Run run = new(isOpen: false, tellsTrash);

			Assert.IsTrue(await run.ApplyAsync([.. new[] { first, second, third }.Select(name => s_changes.Single(change => change.Name == name))]));
			Assert.IsNull(await run.UndoAndRedoAsync(TestContext.CancellationToken), $"The trash tells the documents: {tellsTrash}.");
		}
	}

	// The entry of a host does not tell what it writes, so the undo of the create cannot know that its file is empty by then.
	[TestMethod]
	[DataRow("generated")]
	[DataRow("the work of a person")]
	public async Task ACreatedFileThatASilentEntryWroteAndAnEditRenamed_IsRefusedAndStaysAsItIs(string text)
	{
		await using Run run = new(isOpen: false, tellsTrash: false);

		Assert.IsTrue(await run.ApplyAsync(
			s_changes.Single(change => change.Name == "create b"),
			new Change("write b", run => run.WriteSilentlyAsync("b.txt", "generated")),
			new Change("edit that renames b to f", run => run.EditAsync(new RenameFile(run.UriOf("b.txt"), run.UriOf("f.txt"))))
		));

		File.WriteAllText(run.PathOf("f.txt"), text);

		string? failure = await run.UndoAndRedoAsync(TestContext.CancellationToken);

		Assert.IsNotNull(failure);
		Assert.StartsWith("undo: Refused", failure);
		Assert.AreEqual(text, File.ReadAllText(run.PathOf("f.txt")));
		Assert.IsFalse(File.Exists(run.PathOf("b.txt")));
	}

	[TestMethod]
	public async Task ACreatedFileThatAnEditFilledAndAViewShows_SaysToCloseItAndGoesThen()
	{
		await using Run run = new(isOpen: false, tellsTrash: false);

		Assert.IsTrue(await run.ApplyAsync(
			s_changes.Single(change => change.Name == "create b"),
			s_changes.Single(change => change.Name == "edit b")
		));

		FakePublishingView view = await run.ShowAsync("b.txt");

		Assert.AreEqual(
			"undo: Refused, Create b.txt: The undo would empty \"b.txt\" only in its open document, and the file keeps its text. "
				+ "Close the document, then undo again.",
			await run.UndoAndRedoAsync(TestContext.CancellationToken)
		);

		Assert.AreEqual("1", File.ReadAllText(run.PathOf("b.txt")));

		await run.CloseAsync("b.txt", view);
		Assert.IsNull(await run.UndoAndRedoAsync(TestContext.CancellationToken));
	}

	private sealed record Change(string Name, Func<Run, Task<bool>> ApplyAsync);

	/// <summary>A folder with two files, and one command that changes it.</summary>
	private sealed class Run : IAsyncDisposable
	{
		private readonly DocumentFileTestHost _host = new();
		private readonly DocumentHistoryTracker _histories;
		private readonly FileOperationService _files;
		private readonly bool _isOpen;

		private string _before = string.Empty;
		private string _after = string.Empty;

		/// <param name="isOpen">Whether the store tracks the files before the command.</param>
		/// <param name="tellsTrash">
		/// Whether the trash moves the files through the documents, so their histories follow, or on its own as that of a system does.
		/// </param>
		internal Run(bool isOpen, bool tellsTrash)
		{
			_histories = new DocumentHistoryTracker(_host.Coordinator);
			_isOpen = isOpen;

			_files = new FileOperationService(
				_host.FileSystem,
				participants: [_host.Participant],
				history: _histories.UndoTracker.GetOrCreateHistory("tree"),
				trash: new FolderFileTrash(tellsTrash ? _host.FileSystem : new LocalWritableFileTreeFileSystem(), PathOf(TrashFolder))
			);

			_ = _host.Write("a.txt", "A");
			_ = _host.Write(Path.Combine("d", "a.txt"), "D");
			_ = Directory.CreateDirectory(PathOf("c"));
			_ = Directory.CreateDirectory(PathOf(TrashFolder));
		}

		internal string Folder => _host.Folder;

		internal string PathOf(string relativePath) => Path.Combine(_host.Folder, relativePath.Replace('/', Path.DirectorySeparatorChar));

		internal DocumentUri UriOf(string relativePath) => DocumentUri.FromLocalPath(PathOf(relativePath));

		internal TextDocumentEdit Insert(string relativePath) =>
			new(UriOf(relativePath), [new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), "1")]);

		internal async Task<bool> EditAsync(WorkspaceChange change)
		{
			if (change is TextDocumentEdit { DocumentUri.LocalPath: var path } && !File.Exists(path))
				return false;

			WorkspaceEditApplier applier = new(
				_host.Coordinator,
				new WorkspaceEditApplierOptions
				{
					OpenOptions = DocumentOpenOptions.Default,
					SaveUnattachedDocuments = true,
					CloseSavedOpenedDocuments = true,
					Histories = _histories,
				}
			);

			return (await applier.ApplyAsync(new WorkspaceEdit([change]))).Succeeded;
		}

		internal async Task<bool> RunAsync(Func<FileOperationService, Task<FileOperationResult>> run) =>
			(await run(_files)).Outcome == FileOperationOutcome.Completed;

		internal Task<bool> WriteSilentlyAsync(string relativePath, string text)
		{
			string path = PathOf(relativePath);
			string before = File.ReadAllText(path);

			File.WriteAllText(path, text);
			_files.History.Record(UndoEntryFactory.Create("Write", () => File.WriteAllText(path, before), () => File.WriteAllText(path, text)));

			return Task.FromResult(true);
		}

		internal async Task<FakePublishingView> ShowAsync(string relativePath)
		{
			var view = new FakePublishingView("editor");
			_ = await _host.OpenAsync(PathOf(relativePath), view);

			return view;
		}

		internal async Task CloseAsync(string relativePath, FakePublishingView view)
		{
			_host.Coordinator.DetachView(view);
			Assert.IsTrue(_host.Store.TryGetSnapshot(UriOf(relativePath), out DocumentSnapshot? snapshot));
			_ = await _host.Coordinator.CloseAsync(new DocumentCloseRequest(snapshot.Identity));
		}

		internal async Task<bool> ApplyAsync(params Change[] changes)
		{
			if (_isOpen)
			{
				_ = await _host.OpenAsync(PathOf("a.txt"));
				_ = await _host.OpenAsync(PathOf("d/a.txt"));
			}

			_before = Read();

			using (_histories.UndoTracker.BeginGroup("Command"))
			{
				foreach (Change change in changes)
				{
					if (!await change.ApplyAsync(this))
						return false;
				}
			}

			_after = Read();
			return true;
		}

		// A second round shows that the first one left the step as it was.
		internal async Task<string?> UndoAndRedoAsync(CancellationToken cancellationToken)
		{
			for (int round = 0; round < 2; round++)
			{
				if (await StepAsync(isRedo: false, _before, cancellationToken) is { } undo)
					return $"undo: {undo}";

				if (await StepAsync(isRedo: true, _after, cancellationToken) is { } redo)
					return $"redo: {redo}";
			}

			return null;
		}

		public async ValueTask DisposeAsync()
		{
			_histories.Dispose();
			await _host.DisposeAsync();
		}

		private async Task<string?> StepAsync(bool isRedo, string expected, CancellationToken cancellationToken)
		{
			string[] names = ["a.txt", "b.txt", "d", "d/a.txt", "e", "e/a.txt"];

			UndoStep? step = names
				.Select(name => _histories.TryGetHistory(UriOf(name), out UndoHistory? history) ? history : null)
				.Append(_files.History)
				.Select(history => isRedo ? history?.NextRedo : history?.NextUndo)
				.FirstOrDefault(step => step is not null);

			if (step is null)
				return "no step";

			UndoResult result = isRedo ? await step.History.RedoAsync(step, cancellationToken) : await step.History.UndoAsync(step, cancellationToken);
			string actual = Read();

			return result.Outcome != UndoOutcome.Applied ? $"{result.Outcome}, {result.Message}"
				: actual != expected ? $"the files are {actual} and not {expected}"
				: null;
		}

		private string Read() => string.Join(
			", ",
			Directory
				.EnumerateFileSystemEntries(_host.Folder, "*", SearchOption.AllDirectories)
				.Where(path => !path.StartsWith(PathOf(TrashFolder), StringComparison.Ordinal))
				.Order(StringComparer.Ordinal)
				.Select(path => Path.GetRelativePath(_host.Folder, path) + (File.Exists(path) ? $"='{File.ReadAllText(path)}'" : string.Empty))
		);
	}
}
