namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileOperationPlannerCreateTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private FileOperationPlanner CreatePlanner() => new(_tree, FileNamePolicy.Windows);

	[TestMethod]
	public void PlanCreate_OfANestedPath_CreatesTheFoldersAndTheFile()
	{
		FileOperationPlan plan = CreatePlanner().PlanCreate(_tree.Root, "a/b/c.txt", isFolder: false);

		CollectionAssert.AreEqual(
			new[] { FileOperationKind.CreateFolder, FileOperationKind.CreateFolder, FileOperationKind.CreateFile },
			plan.Steps.Select(step => step.Kind).ToArray()
		);

		CollectionAssert.AreEqual(new[] { _tree.PathOf("a"), _tree.PathOf("a/b"), _tree.PathOf("a/b/c.txt") }, plan.Steps.Select(step => step.Path).ToArray());
		CollectionAssert.AreEqual(new[] { _tree.PathOf("a/b/c.txt") }, plan.ResultPaths.ToArray());

		Assert.IsFalse(plan.IsRefused);
	}

	[TestMethod]
	public void PlanCreate_AcceptsBothSlashesOnEverySystem()
	{
		FileOperationPlan plan = CreatePlanner().PlanCreate(_tree.Root, "a\\b/c", isFolder: false);

		Assert.HasCount(3, plan.Steps);
		Assert.AreEqual(FileOperationKind.CreateFile, plan.Steps[2].Kind);
	}

	[TestMethod]
	public void PlanCreate_WithATrailingSlash_MakesTheLastSegmentAFolder()
	{
		FileOperationPlan plan = CreatePlanner().PlanCreate(_tree.Root, "a/b/", isFolder: false);

		Assert.IsTrue(plan.Steps.All(step => step.Kind == FileOperationKind.CreateFolder));
		Assert.HasCount(2, plan.Steps);
	}

	[TestMethod]
	public void PlanCreate_WithTheFolderHint_MakesTheLastSegmentAFolder()
	{
		FileOperationPlan plan = CreatePlanner().PlanCreate(_tree.Root, "docs", isFolder: true);
		Assert.AreEqual(FileOperationKind.CreateFolder, plan.Steps[0].Kind);
	}

	[TestMethod]
	public void PlanCreate_IgnoresEmptySegments()
	{
		FileOperationPlan plan = CreatePlanner().PlanCreate(_tree.Root, "a//b", isFolder: false);
		CollectionAssert.AreEqual(new[] { _tree.PathOf("a"), _tree.PathOf("a/b") }, plan.Steps.Select(step => step.Path).ToArray());
	}

	[TestMethod]
	[DataRow("/a")]
	[DataRow("\\a")]
	[DataRow("..")]
	[DataRow("a/../b")]
	[DataRow("a/./b")]
	[DataRow("")]
	[DataRow("///")]
	[DataRow("con")]
	[DataRow("a/b:c")]
	public void PlanCreate_RefusesWhatIsNotARelativeValidPath(string input)
	{
		FileOperationPlan plan = CreatePlanner().PlanCreate(_tree.Root, input, isFolder: false);

		Assert.IsTrue(plan.IsRefused, input);
		Assert.IsTrue(plan.IsEmpty, input);
	}

	[TestMethod]
	public void PlanCreate_ReusesAnExistingFolder()
	{
		_ = _tree.AddFolder("src");

		FileOperationPlan plan = CreatePlanner().PlanCreate(_tree.Root, "src/new/file.cs", isFolder: false);

		CollectionAssert.AreEqual(new[] { _tree.PathOf("src/new"), _tree.PathOf("src/new/file.cs") }, plan.Steps.Select(step => step.Path).ToArray());
	}

	[TestMethod]
	public void PlanCreate_ThroughAFile_IsRefused()
	{
		_ = _tree.AddFile("src");

		FileOperationPlan plan = CreatePlanner().PlanCreate(_tree.Root, "src/new.cs", isFolder: false);

		Assert.IsTrue(plan.IsRefused);
		StringAssert.Contains(plan.Issue?.Message, "is a file");
	}

	[TestMethod]
	public void PlanCreate_OfAnExistingItem_IsRefused()
	{
		_ = _tree.AddFile("a.txt");

		Assert.IsTrue(CreatePlanner().PlanCreate(_tree.Root, "a.txt", isFolder: false).IsRefused);
		Assert.IsTrue(CreatePlanner().PlanCreate(_tree.Root, "A.TXT", isFolder: false).IsRefused);
	}

	[TestMethod]
	public void PlanCreate_OnACaseSensitiveSystem_TreatsDifferentCasesAsDifferentNames()
	{
		FakeWritableFileTree linux = new(TestPaths.Root, ignoreCase: false);
		_ = linux.AddFile("a.txt");

		FileOperationPlan plan = new FileOperationPlanner(linux, FileNamePolicy.Linux).PlanCreate(linux.Root, "A.txt", isFolder: false);

		Assert.IsFalse(plan.IsRefused);
	}

	[TestMethod]
	public void PlanCreate_WithAWarningName_StillPlansAndReportsTheWarning()
	{
		FileOperationPlan plan = new FileOperationPlanner(_tree, FileNamePolicy.Linux).PlanCreate(_tree.Root, ".env", isFolder: false);

		Assert.IsFalse(plan.IsRefused);
		Assert.HasCount(1, plan.Steps);
		Assert.AreEqual(TreeListEditSeverity.Warning, plan.Issue?.Severity);
	}

	[TestMethod]
	public void PlanCreate_NeverTrimsAName()
	{
		FileOperationPlan plan = new FileOperationPlanner(_tree, FileNamePolicy.Linux).PlanCreate(_tree.Root, " spaced ", isFolder: false);
		Assert.AreEqual(_tree.PathOf(" spaced "), plan.Steps[0].Path);
	}

	[TestMethod]
	public void PlanCreate_InAMissingParent_PlansTheWholeChain()
	{
		FileOperationPlan plan = CreatePlanner().PlanCreate(_tree.PathOf("missing"), "a.txt", isFolder: false);

		Assert.HasCount(1, plan.Steps);
		Assert.IsFalse(plan.IsRefused);
	}

	[TestMethod]
	public void CreateInverse_OfACreation_DeletesWhatWasCreatedInReverseOrderAndOnlyIfEmpty()
	{
		FileOperationPlan plan = CreatePlanner().PlanCreate(_tree.Root, "a/b/c.txt", isFolder: false);

		FileOperationPlan? inverse = FileOperationPlanner.CreateInverse(plan.Label, plan.Steps);

		Assert.IsNotNull(inverse);
		CollectionAssert.AreEqual(new[] { _tree.PathOf("a/b/c.txt"), _tree.PathOf("a/b"), _tree.PathOf("a") }, inverse.Steps.Select(step => step.Path).ToArray());
		Assert.IsTrue(inverse.Steps.All(step => step is { Kind: FileOperationKind.Delete, OnlyIfEmpty: true }));
	}
}
