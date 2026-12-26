using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Localization;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.FileOperations.Tests;

[TestClass]
public sealed class DocumentFileOperationParticipantTests
{
	private static FileOperationStep Delete(string path) => new(FileOperationStepKind.Delete, path);

	[TestMethod]
	public void Constructor_NullCoordinator_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentFileOperationParticipant(null!));

	[TestMethod]
	public async Task Prepare_OfADeleteOfAFileWithUnsavedChanges_RefusesItByName()
	{
		await using DocumentFileTestHost host = new();

		string path = host.Write("a.txt", "alpha");

		await host.OpenAsync(path);
		await host.MakeUnsavedAsync(path, "alpha and more");

		string? refusal = await host.Participant.PrepareAsync(Delete(path), CancellationToken.None);

		Assert.AreEqual("\"a.txt\" has unsaved changes.", refusal);
	}

	[TestMethod]
	public async Task Prepare_WithMessages_WordsTheRefusalOfOneDocumentAndOfSeveral()
	{
		DocumentFileOperationMessages messages = DocumentFileOperationMessages.Default with
		{
			UnsavedFormat = "\"{0}\" ist nicht gespeichert.",
			UnsavedOthersFormat = new PluralText("de", "\"{1}\" und {0} weitere sind nicht gespeichert."),
		};

		await using DocumentFileTestHost host = new(messages: messages);

		string first = host.Write(Path.Combine("lib", "a.txt"), "a");
		string second = host.Write(Path.Combine("lib", "deep", "b.txt"), "b");

		await host.OpenAsync(first);
		await host.MakeUnsavedAsync(first, "a changed");

		Assert.AreEqual("\"a.txt\" ist nicht gespeichert.", await host.Participant.PrepareAsync(Delete(first), CancellationToken.None));

		await host.OpenAsync(second);
		await host.MakeUnsavedAsync(second, "b changed");

		Assert.AreEqual(
			"\"a.txt\" und 1 weitere sind nicht gespeichert.",
			await host.Participant.PrepareAsync(Delete(Path.Combine(host.Folder, "lib")), CancellationToken.None)
		);
	}

	[TestMethod]
	public async Task Prepare_OfADeleteOfAFileWhoseViewHoldsAnEditItHasNotPublished_RefusesIt()
	{
		await using DocumentFileTestHost host = new();

		string path = host.Write("a.txt", "alpha");
		FakePublishingView view = new("view");

		await host.OpenAsync(path, view);

		view.Type("alpha and more");

		string? refusal = await host.Participant.PrepareAsync(Delete(path), CancellationToken.None);

		Assert.AreEqual("\"a.txt\" has unsaved changes.", refusal);
	}

	[TestMethod]
	public async Task Prepare_OfADeleteOfACleanDocumentOrAFileNoDocumentTracks_AcceptsIt()
	{
		await using DocumentFileTestHost host = new();

		string tracked = host.Write("a.txt", "alpha");
		string untracked = host.Write("b.txt", "beta");

		await host.OpenAsync(tracked);

		Assert.IsNull(await host.Participant.PrepareAsync(Delete(tracked), CancellationToken.None));
		Assert.IsNull(await host.Participant.PrepareAsync(Delete(untracked), CancellationToken.None));
	}

	[TestMethod]
	public async Task Prepare_OfADeleteOfAFolderWithSeveralUnsavedDocuments_NamesTheFirstAndCountsTheRest()
	{
		await using DocumentFileTestHost host = new();

		string first = host.Write(Path.Combine("lib", "a.txt"), "a");
		string second = host.Write(Path.Combine("lib", "deep", "b.txt"), "b");
		string clean = host.Write(Path.Combine("lib", "c.txt"), "c");

		await host.OpenAsync(first);
		await host.OpenAsync(second);
		await host.OpenAsync(clean);
		await host.MakeUnsavedAsync(first, "a changed");
		await host.MakeUnsavedAsync(second, "b changed");

		string? refusal = await host.Participant.PrepareAsync(Delete(Path.Combine(host.Folder, "lib")), CancellationToken.None);

		Assert.AreEqual("\"a.txt\" and 1 more document have unsaved changes.", refusal);
	}

	[TestMethod]
	public async Task Prepare_OfSeveralUnsavedDocumentsInAPluralLanguage_PicksTheFormOfTheCountOfTheRest()
	{
		DocumentFileOperationMessages messages = DocumentFileOperationMessages.Default with
		{
			UnsavedOthersFormat = new PluralText("pl", "\"{1}\" i {0} innych dokumentow ma niezapisane zmiany.")
			{
				One = "\"{1}\" i {0} inny dokument ma niezapisane zmiany.",
				Few = "\"{1}\" i {0} inne dokumenty maja niezapisane zmiany.",
			},
		};

		await using DocumentFileTestHost host = new(messages: messages);

		string first = host.Write(Path.Combine("lib", "a.txt"), "a");
		string second = host.Write(Path.Combine("lib", "b.txt"), "b");
		string third = host.Write(Path.Combine("lib", "c.txt"), "c");

		foreach (string path in new[] { first, second, third })
		{
			await host.OpenAsync(path);
			await host.MakeUnsavedAsync(path, "changed");
		}

		string? refusal = await host.Participant.PrepareAsync(Delete(Path.Combine(host.Folder, "lib")), CancellationToken.None);

		Assert.AreEqual("\"a.txt\" i 2 inne dokumenty maja niezapisane zmiany.", refusal);
	}

	[TestMethod]
	public async Task Prepare_OfAFolderThatOnlySharesAPrefixWithAnUnsavedDocument_AcceptsIt()
	{
		await using DocumentFileTestHost host = new();

		string unsaved = host.Write(Path.Combine("library", "a.txt"), "a");

		await host.OpenAsync(unsaved);
		await host.MakeUnsavedAsync(unsaved, "a changed");

		_ = host.Write(Path.Combine("lib", "b.txt"), "b");

		Assert.IsNull(await host.Participant.PrepareAsync(Delete(Path.Combine(host.Folder, "lib")), CancellationToken.None));
	}

	[TestMethod]
	public async Task Prepare_OfAMoveACreateOrACopy_AcceptsThemWhateverTheDocumentsHold()
	{
		await using DocumentFileTestHost host = new();

		string path = host.Write("a.txt", "alpha");

		await host.OpenAsync(path);
		await host.MakeUnsavedAsync(path, "alpha and more");

		foreach (
			FileOperationStepKind kind in new[]
			{
				FileOperationStepKind.Move,
				FileOperationStepKind.CreateFile,
				FileOperationStepKind.CreateFolder,
				FileOperationStepKind.Copy,
			}
		)
		{
			Assert.IsNull(await host.Participant.PrepareAsync(new FileOperationStep(kind, path), CancellationToken.None));
		}
	}

	[TestMethod]
	public async Task Prepare_OfADeleteThatNothingRefuses_RunsTheDeletingHookWithTheStep_AndARefusedDeleteDoesNot()
	{
		List<FileOperationStep> deleting = [];

		DocumentFileOperationHooks hooks = new()
		{
			Deleting = (step, _) =>
			{
				deleting.Add(step);
				return ValueTask.CompletedTask;
			},
		};

		await using DocumentFileTestHost host = new(hooks);

		string clean = host.Write("a.txt", "alpha");
		string unsaved = host.Write("b.txt", "beta");

		await host.OpenAsync(unsaved);
		await host.MakeUnsavedAsync(unsaved, "beta and more");

		_ = await host.Participant.PrepareAsync(Delete(unsaved), CancellationToken.None);

		Assert.IsEmpty(deleting, "A delete that was refused is no delete to prepare for.");

		FileOperationStep accepted = Delete(clean);

		_ = await host.Participant.PrepareAsync(accepted, CancellationToken.None);

		Assert.AreEqual(accepted, Assert.ContainsSingle(deleting));
	}

	[TestMethod]
	public async Task Complete_RunsTheHookOfTheStepKind_WithTheStep()
	{
		List<string> calls = [];

		ValueTask Record(string name, FileOperationStep step)
		{
			calls.Add($"{name}:{step.TargetPath}");
			return ValueTask.CompletedTask;
		}

		DocumentFileOperationHooks hooks = new()
		{
			Created = (step, _) => Record("created", step),
			Moved = (step, _) => Record("moved", step),
			Deleted = (step, _) => Record("deleted", step),
		};

		await using DocumentFileTestHost host = new(hooks);

		foreach (
			FileOperationStepKind kind in new[]
			{
				FileOperationStepKind.CreateFile,
				FileOperationStepKind.Move,
				FileOperationStepKind.Delete,
				FileOperationStepKind.CreateFolder,
				FileOperationStepKind.Copy,
				FileOperationStepKind.Restore,
			}
		)
		{
			await host.Participant.CompleteAsync(new FileOperationStep(kind, "p"), CancellationToken.None);
		}

		Assert.AreSequenceEqual(["created:p", "moved:p", "deleted:p"], calls);
	}

	[TestMethod]
	public async Task Failed_OfADelete_RunsTheDeleteFailedHookWithTheFailure_AndOfOtherStepsDoesNot()
	{
		List<Exception> failures = [];

		DocumentFileOperationHooks hooks = new()
		{
			DeleteFailed = (_, failure, _) =>
			{
				failures.Add(failure);
				return ValueTask.CompletedTask;
			},
		};

		await using DocumentFileTestHost host = new(hooks);

		IOException failure = new("The disk is full.");

		await host.Participant.RollbackAsync(new FileOperationStep(FileOperationStepKind.Move, "p"), failure, CancellationToken.None);
		await host.Participant.RollbackAsync(Delete("p"), failure, CancellationToken.None);

		Assert.AreSame(failure, Assert.ContainsSingle(failures));
	}

	[TestMethod]
	public async Task WithNoHooks_EveryMemberStillWorks()
	{
		await using DocumentFileTestHost host = new();

		FileOperationStep step = Delete("p");

		await host.Participant.CompleteAsync(step, CancellationToken.None);
		await host.Participant.RollbackAsync(step, new IOException("failure"), CancellationToken.None);
	}

	[TestMethod]
	public async Task AServiceWithTheParticipant_RefusesTheDeleteOfUnsavedText_AndDeletesTheSavedDocument()
	{
		await using DocumentFileTestHost host = new();

		string path = host.Write("a.txt", "alpha");
		FileOperationService service = new(host.FileSystem, participants: [host.Participant]);

		await host.OpenAsync(path);
		await host.MakeUnsavedAsync(path, "alpha and more");

		FileOperationResult refused = await service.DeletePermanentlyAsync([path], CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Refused, refused.Outcome);
		Assert.AreEqual("\"a.txt\" has unsaved changes.", refused.Message);
		Assert.IsTrue(File.Exists(path));
		Assert.IsTrue(host.IsTracked(path));

		await host.Coordinator.DiscardAsync(new DocumentDiscardRequest(host.Store.GetSnapshots().Single().Identity));

		FileOperationResult deleted = await service.DeletePermanentlyAsync([path], CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Completed, deleted.Outcome);
		Assert.IsFalse(File.Exists(path));
		Assert.IsFalse(host.IsTracked(path));
	}

	// The copies go one after the other, and one whose original changed since cannot come back.
	[TestMethod]
	[DataRow("a.txt", "b.txt", null)]
	[DataRow("a.txt", "b.txt", "b")]
	[DataRow("a.txt", "b.txt", "newer b")]
	[DataRow("lib/a.txt", "b.txt", "newer b")]
	public async Task AServiceWithTheParticipant_RefusesTheUndoOfCopiesBeforeOneIsGone(string unsaved, string other, string? savedSince)
	{
		await using DocumentFileTestHost host = new();

		string original = host.Write(unsaved, "a");
		string otherOriginal = host.Write(other, "b");
		string target = Path.Combine(host.Folder, "target");
		string copy = Path.Combine(target, unsaved);
		string otherCopy = Path.Combine(target, other);
		_ = Directory.CreateDirectory(target);

		FileOperationService service = new(host.FileSystem, participants: [host.Participant]);
		string item = unsaved.Contains('/', StringComparison.Ordinal) ? Path.GetDirectoryName(original)! : original;
		_ = await service.TransferAsync([item, otherOriginal], target, FileTransferMode.Copy);

		await host.OpenAsync(copy);
		await host.MakeUnsavedAsync(copy, "a and more");

		if (savedSince is not null)
			File.WriteAllText(otherOriginal, savedSince);

		for (int attempt = 0; attempt < 2; attempt++)
		{
			UndoResult undo = await service.History.UndoAsync();

			Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
			Assert.EndsWith("\"a.txt\" has unsaved changes.", undo.Message);
			Assert.AreEqual("b", File.ReadAllText(otherCopy));
			Assert.IsTrue(host.IsTracked(copy));
			Assert.IsTrue(service.History.CanUndo);
		}

		await host.Coordinator.DiscardAsync(new DocumentDiscardRequest(host.Store.GetSnapshots().Single().Identity));

		Assert.AreEqual(UndoOutcome.Applied, (await service.History.UndoAsync()).Outcome);
		Assert.IsFalse(File.Exists(copy));
		Assert.IsFalse(File.Exists(otherCopy));
	}

	[TestMethod]
	public async Task Check_OfADelete_AsksForTheDocumentsThatWillBeThere()
	{
		await using DocumentFileTestHost host = new();

		string path = host.Write(Path.Combine("lib", "a.txt"), "a");
		string folder = Path.GetDirectoryName(path)!;
		string moved = Path.Combine(host.Folder, "moved");
		FileForecast files = new(LocalPathComparisonPolicy.ForCurrentPlatform);

		await host.OpenAsync(path);
		Assert.IsNull(await CheckAsync(folder, files));

		await host.MakeUnsavedAsync(path, "a and more");

		Assert.AreEqual("\"a.txt\" has unsaved changes.", await CheckAsync(path, files));
		Assert.AreEqual("\"a.txt\" has unsaved changes.", await CheckAsync(folder, files));
		Assert.AreEqual("\"a.txt\" has unsaved changes.", await CheckAsync(moved, files.AfterMove(folder, moved)));

		// The document leaves the place, or a change that runs first settles its text.
		Assert.IsNull(await CheckAsync(folder, files.AfterMove(folder, moved)));
		Assert.IsNull(await CheckAsync(folder, files.AfterWrite(path, "a", isSaved: false)));

		ValueTask<string?> CheckAsync(string target, FileForecast after) => host.Participant.CheckAsync(Delete(target), after, CancellationToken.None);
	}
}
