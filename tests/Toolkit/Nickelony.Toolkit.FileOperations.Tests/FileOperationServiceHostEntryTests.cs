namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Covers a group on the real disk in which an entry of the host writes the file that the operations create, copy and rename.
/// </summary>
[TestClass]
public sealed class FileOperationServiceHostEntryTests
{
	private const string TextOfAPerson = "the work of a person";

	public required TestContext TestContext { get; set; }

	// The entry of the host overwrites what it finds, so nothing but the check before it saves the text.
	[TestMethod]
	[DataRow("create write")]
	[DataRow("create write rename")]
	[DataRow("create rename write")]
	[DataRow("copy write")]
	public async Task UndoAsync_AfterAPersonEditedTheFile_IsRefusedAndKeepsTheText(string plan)
	{
		using TestHost host = new();
		string file = await host.RunAsync(plan, tellsWhatItWrites: false);

		File.WriteAllText(file, TextOfAPerson);

		for (int attempt = 0; attempt < 2; attempt++)
		{
			UndoResult undo = await host.History.UndoAsync(TestContext.CancellationToken);

			Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
			Assert.AreEqual(TextOfAPerson, File.ReadAllText(file));
			Assert.IsTrue(host.History.CanUndo);
		}
	}

	[TestMethod]
	[DataRow("create write rename")]
	[DataRow("create rename write")]
	[DataRow("create write delete")]
	public async Task UndoAsync_OfAFileThatAnEntryOfTheHostWrote_NeedsThatTheEntryTellsIt(string plan)
	{
		using TestHost silent = new();
		_ = await silent.RunAsync(plan, tellsWhatItWrites: false);
		string[] after = silent.ReadDisk();

		UndoResult refused = await silent.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome, refused.Message);
		Assert.Contains("not empty", refused.Message!);
		Assert.AreSequenceEqual(after, silent.ReadDisk());

		using TestHost telling = new();
		string[] before = telling.ReadDisk();
		_ = await telling.RunAsync(plan, tellsWhatItWrites: true);

		for (int round = 0; round < 2; round++)
		{
			Assert.AreEqual(UndoOutcome.Applied, (await telling.History.UndoAsync(TestContext.CancellationToken)).Outcome);
			Assert.AreSequenceEqual(before, telling.ReadDisk());

			Assert.AreEqual(UndoOutcome.Applied, (await telling.History.RedoAsync(TestContext.CancellationToken)).Outcome);
			Assert.AreSequenceEqual(after, telling.ReadDisk());
		}
	}

	private sealed class TestHost : IDisposable
	{
		private readonly TemporaryFolder _directory = new("fileops-");
		private readonly FileOperationService _service;

		internal TestHost()
		{
			_ = Directory.CreateDirectory(PathOf("copies"));
			File.WriteAllText(PathOf("source.txt"), "source");

			LocalWritableFileTreeFileSystem fileSystem = LocalWritableFileTreeFileSystem.Instance;

			_service = new FileOperationService(
				fileSystem,
				history: new UndoTracker().CreateHistory("files"),
				trash: new FolderFileTrash(fileSystem, PathOf(".trash"))
			);
		}

		internal UndoHistory History => _service.History;

		/// <summary>Runs the steps of a plan as one group and returns the path that the file has then.</summary>
		internal async Task<string> RunAsync(string plan, bool tellsWhatItWrites)
		{
			string file = PathOf("new.txt");

			using UndoGroup group = History.Tracker.BeginGroup("New script");

			foreach (string step in plan.Split(' '))
			{
				switch (step)
				{
					case "create":
						Expect(await _service.CreateAsync(_directory.Path, "new.txt", isFolder: false));
						break;

					case "copy":
						Expect(await _service.TransferAsync([PathOf("source.txt")], PathOf("copies"), FileTransferMode.Copy));
						file = PathOf(Path.Combine("copies", "source.txt"));
						break;

					case "rename":
						Expect(await _service.RenameAsync(file, "renamed.txt"));
						file = PathOf("renamed.txt");
						break;

					case "delete":
						Expect(await _service.DeleteAsync([file]));
						break;

					default:
						Write(file, "generated", tellsWhatItWrites);
						break;
				}
			}

			return file;
		}

		/// <summary>Lists each file outside the trash with its text.</summary>
		internal string[] ReadDisk() =>
			[
				.. Directory
					.EnumerateFiles(_directory.Path, "*", SearchOption.AllDirectories)
					.Where(file => !file.Contains(".trash", StringComparison.Ordinal))
					.Select(file => $"{Path.GetRelativePath(_directory.Path, file)}: {File.ReadAllText(file)}")
					.Order(StringComparer.Ordinal),
			];

		public void Dispose() => _directory.Dispose();

		private static void Expect(FileOperationResult result) => Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome, result.Message);

		private string PathOf(string name) => LocalPath.Normalize(Path.Combine(_directory.Path, name));

		private void Write(string file, string text, bool tellsWhatItWrites)
		{
			string before = File.ReadAllText(file);
			File.WriteAllText(file, text);

			IUndoEntry entry = UndoEntryFactory.Create("Write", () => File.WriteAllText(file, before), () => File.WriteAllText(file, text));
			History.Record(tellsWhatItWrites ? new TellingEntry(entry, file, before, text) : entry);
		}
	}

	private sealed class TellingEntry(IUndoEntry inner, string file, string before, string after) : IUndoEntry, IForeseeableFileChange
	{
		public string Description => inner.Description;

		public UndoPlaces Places => inner.Places;

		public ValueTask UndoAsync(CancellationToken cancellationToken) => inner.UndoAsync(cancellationToken);

		public ValueTask RedoAsync(CancellationToken cancellationToken) => inner.RedoAsync(cancellationToken);

		public FileForecast Foresee(FileForecast files, bool isRedo) => files.AfterWrite(file, isRedo ? after : before, isSaved: true);
	}
}
