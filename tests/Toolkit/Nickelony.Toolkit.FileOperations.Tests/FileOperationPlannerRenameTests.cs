namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class FileOperationPlannerRenameTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private FileOperationPlanner CreatePlanner() => new(_tree, FileNamePolicy.Windows);

	[TestMethod]
	public void PlanRename_MovesTheItemToTheNewNameInItsFolder()
	{
		string file = _tree.AddFile("src/a.txt");

		FileOperationPlan plan = CreatePlanner().PlanRename(file, "b.txt");

		Assert.HasCount(1, plan.Steps);
		Assert.AreEqual(FileOperationStepKind.Move, plan.Steps[0].Kind);
		Assert.AreEqual(file, plan.Steps[0].SourcePath);
		Assert.AreEqual(_tree.PathOf("src/b.txt"), plan.Steps[0].TargetPath);

		Assert.AreSequenceEqual([_tree.PathOf("src/b.txt")], [.. plan.CreatedPaths]);
	}

	[TestMethod]
	public void PlanRename_ToTheSameName_HasNothingToDo()
	{
		string file = _tree.AddFile("a.txt");

		FileOperationPlan plan = CreatePlanner().PlanRename(file, "a.txt");

		Assert.IsTrue(plan.IsEmpty);
		Assert.IsFalse(plan.IsRefused);
	}

	[TestMethod]
	public void PlanRename_ToAnExistingSibling_IsRefused()
	{
		string file = _tree.AddFile("a.txt");
		_ = _tree.AddFile("b.txt");

		Assert.IsTrue(CreatePlanner().PlanRename(file, "b.txt").IsRefused);
		Assert.IsTrue(CreatePlanner().PlanRename(file, "B.TXT").IsRefused);
	}

	[TestMethod]
	public void PlansOfOneItem_WithTheNamesOfTheSystem_ReadNoFolder()
	{
		FakeWritableFileTree tree = new(TestPaths.Root, ignoreCase: FileNamePolicy.ForCurrentPlatform.PathComparison.IgnoreCase);
		FileOperationPlanner planner = new(tree);
		string file = tree.AddFile("a.txt");
		string folder = tree.AddFolder("folder");
		_ = tree.AddFile("b.txt");

		Assert.IsFalse(planner.PlanRename(file, "c.txt").IsRefused);
		Assert.IsTrue(planner.PlanRename(file, "b.txt").IsRefused);
		Assert.IsFalse(planner.PlanCreate(tree.Root, "folder/c.txt", isFolder: false).IsRefused);
		Assert.IsTrue(planner.PlanCreate(tree.Root, "b.txt", isFolder: false).IsRefused);
		Assert.IsEmpty(planner.FindTransferConflicts([file], folder));

		Assert.AreEqual(0, tree.ReadCount, "A listing grows with the folder, so many operations in one folder would take ever longer.");
	}

	[TestMethod]
	public void PlanRename_ThatOnlyChangesTheCase_GoesThroughATemporaryName()
	{
		string file = _tree.AddFile("a.txt");

		FileOperationPlan plan = CreatePlanner().PlanRename(file, "A.txt");

		Assert.HasCount(2, plan.Steps);
		Assert.AreEqual(plan.Steps[0].TargetPath, plan.Steps[1].SourcePath);
		Assert.AreEqual(_tree.PathOf("A.txt"), plan.Steps[1].TargetPath);
	}

	[TestMethod]
	public void PlanRename_ThatOnlyChangesTheCaseOnACaseSensitiveSystem_IsOneMove()
	{
		FakeWritableFileTree linux = new(TestPaths.Root, ignoreCase: false);
		string file = linux.AddFile("a.txt");

		FileOperationPlan plan = new FileOperationPlanner(linux, FileNamePolicy.Linux).PlanRename(file, "A.txt");

		Assert.HasCount(1, plan.Steps);
	}

	[TestMethod]
	[DataRow("x/y")]
	[DataRow("x\\y")]
	[DataRow("")]
	[DataRow("con")]
	[DataRow("bad:name")]
	public void PlanRename_ToAnInvalidName_IsRefused(string name)
	{
		string file = _tree.AddFile("a.txt");
		Assert.IsTrue(CreatePlanner().PlanRename(file, name).IsRefused, name);
	}

	[TestMethod]
	public void PlanRename_WithASeparator_ExplainsThatAMoveChangesTheFolder()
	{
		string file = _tree.AddFile("a.txt");
		Assert.Contains("Move the item", CreatePlanner().PlanRename(file, "x/y").Issue?.Message!);
	}

	[TestMethod]
	public void CreateInverse_OfARename_MovesBack()
	{
		string file = _tree.AddFile("a.txt");
		FileOperationPlan plan = CreatePlanner().PlanRename(file, "b.txt");

		FileOperationPlan? inverse = FileOperationPlanner.CreateInverse(plan.Label, plan.Steps, FileOperationMessages.Default);

		Assert.IsNotNull(inverse);
		Assert.AreEqual(file, inverse.Steps[0].TargetPath);
		Assert.AreEqual(_tree.PathOf("b.txt"), inverse.Steps[0].SourcePath);
	}

	[TestMethod]
	public void CreateInverse_OfADeleteOrAReplacingMove_IsNotPossible()
	{
		Assert.IsNull(FileOperationPlanner.CreateInverse("Delete", [new FileOperationStep(FileOperationStepKind.Delete, _tree.PathOf("a"))], FileOperationMessages.Default));

		Assert.IsNull(
			FileOperationPlanner.CreateInverse(
				"Move",
				[new FileOperationStep(FileOperationStepKind.Move, _tree.PathOf("b")) { SourcePath = _tree.PathOf("a"), Overwrite = true }],
				FileOperationMessages.Default
			)
		);
	}
}
