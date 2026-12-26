namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class FileOperationPlannerTransferTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private FileOperationPlanner CreatePlanner() => new(_tree, FileNamePolicy.Windows);

	[TestMethod]
	public void PlanTransfer_Move_PlansOneMovePerRoot()
	{
		string a = _tree.AddFile("a.txt");
		string b = _tree.AddFile("b.txt");
		string target = _tree.AddFolder("target");

		FileOperationPlan plan = CreatePlanner().PlanTransfer([a, b], target, FileTransferMode.Move);

		Assert.AreSequenceEqual([_tree.PathOf("target/a.txt"), _tree.PathOf("target/b.txt")], [.. plan.Steps.Select(step => step.TargetPath)]);

		Assert.IsTrue(plan.Steps.All(step => step.Kind == FileOperationStepKind.Move));
		Assert.AreEqual("Move 2 items", plan.Label);
		Assert.IsTrue(plan.IsReversible);
	}

	[TestMethod]
	public void PlanTransfer_Copy_PlansCopies()
	{
		string a = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		FileOperationPlan plan = CreatePlanner().PlanTransfer([a], target, FileTransferMode.Copy);

		Assert.AreEqual(FileOperationStepKind.Copy, plan.Steps[0].Kind);
		Assert.AreEqual("Copy a.txt", plan.Label);
	}

	[TestMethod]
	public void PlanTransfer_LeavesOutAnItemBelowAnotherSelectedItem()
	{
		string folder = _tree.AddFolder("src");
		string child = _tree.AddFile("src/a.txt");
		string target = _tree.AddFolder("target");

		FileOperationPlan plan = CreatePlanner().PlanTransfer([child, folder], target, FileTransferMode.Move);

		Assert.HasCount(1, plan.Steps);
		Assert.AreEqual(folder, plan.Steps[0].SourcePath);
	}

	[TestMethod]
	public void PlanTransfer_OfAFolderIntoItselfOrBelow_IsRefused()
	{
		string folder = _tree.AddFolder("src");
		string inner = _tree.AddFolder("src/inner");

		Assert.IsTrue(CreatePlanner().PlanTransfer([folder], folder, FileTransferMode.Move).IsRefused);
		Assert.IsTrue(CreatePlanner().PlanTransfer([folder], inner, FileTransferMode.Copy).IsRefused);
	}

	[TestMethod]
	public void PlanTransfer_OfAFolderToASiblingWithAPrefixName_IsAllowed()
	{
		string folder = _tree.AddFolder("src");
		string sibling = _tree.AddFolder("src2");

		Assert.IsFalse(CreatePlanner().PlanTransfer([folder], sibling, FileTransferMode.Move).IsRefused);
	}

	[TestMethod]
	public void PlanTransfer_MovingIntoTheFolderTheItemIsIn_ChangesNothing()
	{
		string file = _tree.AddFile("src/a.txt");

		FileOperationPlan plan = CreatePlanner().PlanTransfer([file], _tree.PathOf("src"), FileTransferMode.Move);

		Assert.IsTrue(plan.IsEmpty);
		Assert.IsFalse(plan.IsRefused);
	}

	[TestMethod]
	public void PlanTransfer_CopyingIntoTheFolderTheItemIsIn_MakesACopyUnderANewName()
	{
		string file = _tree.AddFile("src/a.txt");

		FileOperationPlan plan = CreatePlanner().PlanTransfer([file], _tree.PathOf("src"), FileTransferMode.Copy);

		Assert.AreEqual(_tree.PathOf("src/a copy.txt"), plan.Steps[0].TargetPath);
	}

	[TestMethod]
	public void PlanTransfer_IntoAMissingFolder_IsRefused()
	{
		string file = _tree.AddFile("a.txt");
		Assert.IsTrue(CreatePlanner().PlanTransfer([file], _tree.PathOf("missing"), FileTransferMode.Move).IsRefused);
	}

	[TestMethod]
	public void FindTransferConflicts_NamesTheItemsThatLandOnExistingOnes()
	{
		string a = _tree.AddFile("a.txt");
		string b = _tree.AddFile("b.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt");
		_ = _tree.AddFolder("target/b.txt");

		IReadOnlyList<FileConflict> conflicts = CreatePlanner().FindTransferConflicts([a, b], target);

		Assert.HasCount(2, conflicts);
		Assert.IsFalse(conflicts[0].DestinationIsDirectory);
		Assert.IsTrue(conflicts[1].DestinationIsDirectory);
	}

	[TestMethod]
	public void FindTransferConflicts_AnItemThatIsAlreadyInTheDestinationFolder_ConflictsWithNothing()
	{
		string file = _tree.AddFile("src/a.txt");

		Assert.IsEmpty(CreatePlanner().FindTransferConflicts([file], _tree.PathOf("src")));
	}

	[TestMethod]
	public void PlanTransfer_WithKeepBoth_PicksTheNextFreeName()
	{
		string a = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt");
		_ = _tree.AddFile("target/a copy.txt");

		FileOperationPlan plan = CreatePlanner()
			.PlanTransfer(
				sourcePaths: [a],
				destinationFolderPath: target,
				mode: FileTransferMode.Move,
				resolutions: new Dictionary<string, FileConflictPolicy> { [a] = FileConflictPolicy.KeepBoth }
			);

		Assert.AreEqual(_tree.PathOf("target/a copy 2.txt"), plan.Steps[0].TargetPath);
	}

	[TestMethod]
	public void PlanTransfer_OfAFolderWithADotInItsName_KeepsBothByAppendingCopyToTheWholeName()
	{
		string folder = _tree.AddFolder("my.folder");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFolder("target/my.folder");

		FileOperationPlan plan = CreatePlanner().PlanTransfer(sourcePaths: [folder], destinationFolderPath: target, mode: FileTransferMode.Copy);

		Assert.AreEqual(_tree.PathOf("target/my.folder copy"), plan.Steps[0].TargetPath);
	}

	[TestMethod]
	public void PlanTransfer_WithoutAResolution_KeepsBoth()
	{
		string a = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt");

		FileOperationPlan plan = CreatePlanner().PlanTransfer([a], target, FileTransferMode.Copy);

		Assert.AreEqual(_tree.PathOf("target/a copy.txt"), plan.Steps[0].TargetPath);
		Assert.IsFalse(plan.Steps[0].Overwrite);
	}

	[TestMethod]
	public void PlanTransfer_WithSkip_LeavesTheItemOut()
	{
		string a = _tree.AddFile("a.txt");
		string b = _tree.AddFile("b.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt");

		FileOperationPlan plan = CreatePlanner()
			.PlanTransfer(
				sourcePaths: [a, b],
				destinationFolderPath: target,
				mode: FileTransferMode.Move,
				resolutions: new Dictionary<string, FileConflictPolicy> { [a] = FileConflictPolicy.Skip }
			);

		Assert.HasCount(1, plan.Steps);
		Assert.AreEqual(b, plan.Steps[0].SourcePath);
	}

	[TestMethod]
	public void PlanTransfer_WithOverwrite_ReplacesAndCannotBeUndone()
	{
		string a = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt");

		FileOperationPlan plan = CreatePlanner()
			.PlanTransfer(
				sourcePaths: [a],
				destinationFolderPath: target,
				mode: FileTransferMode.Move,
				resolutions: new Dictionary<string, FileConflictPolicy> { [a] = FileConflictPolicy.Overwrite }
			);

		Assert.IsTrue(plan.Steps[0].Overwrite);
		Assert.IsFalse(plan.IsReversible);
	}

	[TestMethod]
	[DataRow("t/lib/a.txt", FileTransferMode.Move)]
	[DataRow("t/lib/a.txt", FileTransferMode.Copy)]
	[DataRow("t/lib/sub/lib", FileTransferMode.Move)]
	[DataRow("t/lib", FileTransferMode.Move)]
	[DataRow("t/lib", FileTransferMode.Copy)]
	public void PlanTransfer_WithOverwriteOfAFolderThatHoldsAnotherItem_KeepsBoth(string item, FileTransferMode mode)
	{
		string lib = _tree.AddFolder("x/lib");
		_ = _tree.AddFile("t/lib/a.txt");
		_ = _tree.AddFolder("t/lib/sub/lib");
		string other = _tree.PathOf(item);

		foreach (string[] sources in new string[][] { [lib, other], [other, lib] })
		{
			FileOperationPlan plan = CreatePlanner()
				.PlanTransfer(
					sourcePaths: sources,
					destinationFolderPath: _tree.PathOf("t"),
					mode: mode,
					resolutions: sources.ToDictionary(source => source, _ => FileConflictPolicy.Overwrite)
				);

			Assert.IsTrue(plan.IsReversible);
			Assert.IsTrue(plan.Steps.All(step => !step.Overwrite && step.TargetPath != _tree.PathOf("t/lib")));
			Assert.IsTrue(plan.Steps.Any(step => step.SourcePath == lib));
		}
	}

	[TestMethod]
	public void PlanTransfer_WithOverwriteForTwoItemsOfOneName_ReplacesTheExistingItemOnlyOnce()
	{
		string first = _tree.AddFile("x/a.txt");
		string second = _tree.AddFile("y/a.txt");
		string target = _tree.AddFolder("t");

		_ = _tree.AddFile("t/a.txt");

		FileOperationPlan plan = CreatePlanner()
			.PlanTransfer(
				sourcePaths: [first, second],
				destinationFolderPath: target,
				mode: FileTransferMode.Move,

				resolutions: new Dictionary<string, FileConflictPolicy>
				{
					[first] = FileConflictPolicy.Overwrite,
					[second] = FileConflictPolicy.Overwrite,
				}
			);

		Assert.AreSequenceEqual([_tree.PathOf("t/a.txt"), _tree.PathOf("t/a copy.txt")], [.. plan.Steps.Select(step => step.TargetPath)]);
		Assert.AreSequenceEqual([true, false], [.. plan.Steps.Select(step => step.Overwrite)]);
	}

	[TestMethod]
	public void PlanTransfer_AnswersEachItemOfOneNameOnItsOwn()
	{
		string first = _tree.AddFile("x/a.txt");
		string second = _tree.AddFile("y/a.txt");
		string target = _tree.AddFolder("t");

		_ = _tree.AddFile("t/a.txt");

		FileOperationPlan plan = CreatePlanner()
			.PlanTransfer(
				sourcePaths: [first, second],
				destinationFolderPath: target,
				mode: FileTransferMode.Move,
				resolutions: new Dictionary<string, FileConflictPolicy> { [first] = FileConflictPolicy.Skip, [second] = FileConflictPolicy.Overwrite }
			);

		Assert.HasCount(1, plan.Steps);
		Assert.AreEqual(second, plan.Steps[0].SourcePath);
		Assert.IsTrue(plan.Steps[0].Overwrite);
	}

	[TestMethod]
	public void FindTransferConflicts_ReportsEachItemOfOneNameWithItsOwnSource()
	{
		string first = _tree.AddFile("x/a.txt");
		string second = _tree.AddFile("y/a.txt");
		string target = _tree.AddFolder("t");

		_ = _tree.AddFile("t/a.txt");

		IReadOnlyList<FileConflict> conflicts = CreatePlanner().FindTransferConflicts([first, second], target);

		Assert.AreSequenceEqual([first, second], [.. conflicts.Select(conflict => conflict.SourcePath)]);
	}

	[TestMethod]
	public void PlanTransfer_OverwritingAnItemOfAnotherKind_IsRefused()
	{
		string a = _tree.AddFile("a");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFolder("target/a");

		FileOperationPlan plan = CreatePlanner()
			.PlanTransfer(
				sourcePaths: [a],
				destinationFolderPath: target,
				mode: FileTransferMode.Move,
				resolutions: new Dictionary<string, FileConflictPolicy> { [a] = FileConflictPolicy.Overwrite }
			);

		Assert.IsTrue(plan.IsRefused);
	}

	[TestMethod]
	public void PlanTransfer_OfTwoItemsWithOneNameFromDifferentFolders_GivesTheSecondANewName()
	{
		string first = _tree.AddFile("one/same.txt");
		string second = _tree.AddFile("two/same.txt");
		string target = _tree.AddFolder("target");

		FileOperationPlan plan = CreatePlanner().PlanTransfer([first, second], target, FileTransferMode.Copy);

		Assert.AreSequenceEqual(
			[_tree.PathOf("target/same.txt"), _tree.PathOf("target/same copy.txt")],
			[.. plan.Steps.Select(step => step.TargetPath)]
		);
	}

	[TestMethod]
	public void PlanDelete_PlansOneDeletePerRootAndCannotBeUndone()
	{
		string folder = _tree.AddFolder("src");
		string child = _tree.AddFile("src/a.txt");
		string other = _tree.AddFile("b.txt");

		FileOperationPlan plan = CreatePlanner().PlanDelete([child, folder, other]);

		Assert.AreSequenceEqual([folder, other], [.. plan.Steps.Select(step => step.TargetPath)]);

		Assert.IsFalse(plan.IsReversible);
		Assert.AreEqual("Delete 2 items", plan.Label);
	}

	[TestMethod]
	public void CreateInverse_OfACopy_DeletesTheCopyAndOfAMoveMovesBackInReverseOrder()
	{
		FileOperationStep copy = new(FileOperationStepKind.Copy, _tree.PathOf("t/a")) { SourcePath = _tree.PathOf("a") };
		FileOperationStep move = new(FileOperationStepKind.Move, _tree.PathOf("t/b")) { SourcePath = _tree.PathOf("b") };

		FileOperationPlan? inverse = FileOperationPlanner.CreateInverse("Mixed", [copy, move], FileOperationMessages.Default);

		Assert.IsNotNull(inverse);
		Assert.AreEqual(FileOperationStepKind.Move, inverse.Steps[0].Kind);
		Assert.AreEqual(_tree.PathOf("b"), inverse.Steps[0].TargetPath);
		Assert.AreEqual(FileOperationStepKind.Delete, inverse.Steps[1].Kind);
		Assert.IsFalse(inverse.Steps[1].OnlyIfEmpty);
		Assert.AreEqual("Undo Mixed", inverse.Label);
	}

	[TestMethod]
	public void GetFolderOf_OfAFolder_IsTheFolderItselfAndOfAFileTheFolderAboveIt()
	{
		string folder = _tree.AddFolder("docs");
		string file = _tree.AddFile("docs/a.txt");

		FileOperationPlanner planner = CreatePlanner();

		Assert.AreEqual(folder, planner.GetFolderOf(folder));
		Assert.AreEqual(folder, planner.GetFolderOf(file));
	}

	[TestMethod]
	public void GetFolderOf_OfNull_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => CreatePlanner().GetFolderOf(null!));
}
