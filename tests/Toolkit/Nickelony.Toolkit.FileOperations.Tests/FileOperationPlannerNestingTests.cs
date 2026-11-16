namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class FileOperationPlannerNestingTests
{
	private static readonly FileNestingPolicy s_nesting = new(FileNestingPolicy.DefaultRules, LocalPathComparisonPolicy.CaseInsensitive);

	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private FileOperationPlanner CreatePlanner(FileNestingPolicy? nesting = null) => new(_tree, FileNamePolicy.Windows, nesting ?? s_nesting);

	private (string Source, string Destination)[] Moves(FileOperationPlan plan)
	{
		return
		[
			.. plan.Steps.Select(step =>
				(
					Path.GetRelativePath(_tree.Root, step.SourcePath!).Replace('\\', '/'),
					Path.GetRelativePath(_tree.Root, step.FilePath).Replace('\\', '/')
				)
			),
		];
	}

	[TestMethod]
	public void PlanRename_OfAFile_RenamesTheFilesNestedUnderIt()
	{
		string parent = _tree.AddFile("pages/Counter.razor");

		_ = _tree.AddFile("pages/Counter.razor.cs");
		_ = _tree.AddFile("pages/Counter.razor.css");

		FileOperationPlan plan = CreatePlanner().PlanRename(parent, "Clicker.razor");

		Assert.IsNull(plan.Issue);

		Assert.AreSequenceEqual(
			[
				("pages/Counter.razor", "pages/Clicker.razor"),
				("pages/Counter.razor.cs", "pages/Clicker.razor.cs"),
				("pages/Counter.razor.css", "pages/Clicker.razor.css"),
			],

			Moves(plan),
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);

		Assert.AreEqual(parent, plan.Steps[0].SourcePath, "The file goes first, so a failure of the file leaves the nested files alone.");

		Assert.AreSequenceEqual([_tree.PathOf("pages/Clicker.razor")], [.. plan.ResultPaths]);
	}

	[TestMethod]
	public void PlanRename_WithoutANestingPolicy_RenamesTheFileAlone()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		FileOperationPlan plan = new FileOperationPlanner(_tree, FileNamePolicy.Windows).PlanRename(parent, "Clicker.razor");

		Assert.HasCount(1, plan.Steps);
	}

	[TestMethod]
	public void PlanRename_LeavesTheFilesThatNoRuleNestsUnderTheFile()
	{
		string parent = _tree.AddFile("Counter.razor");

		_ = _tree.AddFile("Counter.razor.cs");
		_ = _tree.AddFile("Counter.md");
		_ = _tree.AddFile("Other.razor.cs");

		FileOperationPlan plan = CreatePlanner().PlanRename(parent, "Clicker.razor");

		Assert.AreSequenceEqual(
			[("Counter.razor", "Clicker.razor"), ("Counter.razor.cs", "Clicker.razor.cs")],
			Moves(plan),
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);
	}

	[TestMethod]
	public void PlanRename_OfAFileOfAChain_RenamesTheWholeChain()
	{
		string parent = _tree.AddFile("Foo.tt");

		_ = _tree.AddFile("Foo.cs");
		_ = _tree.AddFile("Foo.designer.cs");

		FileOperationPlan plan = CreatePlanner().PlanRename(parent, "Bar.tt");

		Assert.AreSequenceEqual(
			[("Foo.tt", "Bar.tt"), ("Foo.cs", "Bar.cs"), ("Foo.designer.cs", "Bar.designer.cs")],
			Moves(plan),
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);
	}

	[TestMethod]
	public void PlanRename_OfANestedFile_RenamesThatFileAlone()
	{
		_ = _tree.AddFile("Counter.razor");

		string nested = _tree.AddFile("Counter.razor.cs");

		FileOperationPlan plan = CreatePlanner().PlanRename(nested, "CounterModel.razor.cs");

		Assert.AreSequenceEqual([("Counter.razor.cs", "CounterModel.razor.cs")], Moves(plan));
	}

	[TestMethod]
	public void PlanRename_OfAFolder_CarriesNoFile()
	{
		string folder = _tree.AddFolder("Counter.razor");

		_ = _tree.AddFile("Counter.razor.cs");

		Assert.HasCount(1, CreatePlanner().PlanRename(folder, "Clicker.razor").Steps);
	}

	[TestMethod]
	public void PlanRename_ToANameThatNoRuleMatches_LeavesTheNestedFilesOfARuleWithACapture()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		Assert.HasCount(1, CreatePlanner().PlanRename(parent, "Counter.html").Steps);
	}

	[TestMethod]
	public void PlanRename_OfAFileWithAFixedName_LeavesItsNestedFiles()
	{
		string parent = _tree.AddFile("package.json");
		_ = _tree.AddFile("package-lock.json");

		Assert.HasCount(1, CreatePlanner().PlanRename(parent, "manifest.json").Steps);
	}

	[TestMethod]
	public void PlanRename_WhenTheNewNameOfANestedFileIsTaken_KeepsThatFileAndWarns()
	{
		string parent = _tree.AddFile("Counter.razor");

		_ = _tree.AddFile("Counter.razor.cs");
		_ = _tree.AddFile("Counter.razor.css");
		_ = _tree.AddFile("Clicker.razor.cs");

		FileOperationPlan plan = CreatePlanner().PlanRename(parent, "Clicker.razor");

		Assert.AreSequenceEqual(
			[("Counter.razor", "Clicker.razor"), ("Counter.razor.css", "Clicker.razor.css")],
			Moves(plan),
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);

		Assert.IsFalse(plan.IsRefused);
		Assert.AreEqual(FileOperationIssueSeverity.Warning, plan.Issue?.Severity);

		Assert.Contains("Counter.razor.cs", plan.Issue?.Message!);
		Assert.Contains("Clicker.razor.cs", plan.Issue?.Message!);
	}

	[TestMethod]
	public void PlanRename_WhenTheNewNameOfANestedFileIsInvalid_KeepsThatFileAndWarns()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		string longName = new('a', 248);
		FileOperationPlan plan = CreatePlanner().PlanRename(parent, longName + ".razor");

		Assert.HasCount(1, plan.Steps);
		Assert.IsFalse(plan.IsRefused);
		Assert.AreEqual(FileOperationIssueSeverity.Warning, plan.Issue?.Severity);

		Assert.Contains("Counter.razor.cs", plan.Issue?.Message!);
	}

	[TestMethod]
	public void PlanRename_KeepsTheWarningOfTheNameOverTheWarningOfANestedFile()
	{
		string parent = _tree.AddFile("Counter.razor");

		_ = _tree.AddFile("Counter.razor.cs");
		_ = _tree.AddFile(".Clicker.razor.cs");

		FileOperationPlan plan = CreatePlanner().PlanRename(parent, ".Clicker.razor");

		Assert.AreEqual(FileOperationIssueSeverity.Warning, plan.Issue?.Severity);
	}

	[TestMethod]
	public void PlanRename_ThatOnlyChangesTheCase_GoesThroughTemporaryNamesForEveryFile()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		FileOperationPlan plan = CreatePlanner().PlanRename(parent, "counter.razor");

		Assert.HasCount(4, plan.Steps);
		Assert.AreEqual(_tree.PathOf("counter.razor"), plan.Steps[1].FilePath);
		Assert.AreEqual(_tree.PathOf("counter.razor.cs"), plan.Steps[3].FilePath);
		Assert.AreEqual(plan.Steps[0].FilePath, plan.Steps[1].SourcePath);
		Assert.AreEqual(plan.Steps[2].FilePath, plan.Steps[3].SourcePath);
	}

	[TestMethod]
	public void PlanRename_ToTheSameName_HasNothingToDoEvenWithNestedFiles()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		Assert.IsTrue(CreatePlanner().PlanRename(parent, "Counter.razor").IsEmpty);
	}

	[TestMethod]
	public void PlanRename_OfAFileWithoutNestedFiles_IsOneMove()
	{
		string file = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Index.razor.cs");

		Assert.HasCount(1, CreatePlanner().PlanRename(file, "Clicker.razor").Steps);
	}

	[TestMethod]
	public void WithListingCache_KeepsTheNestingPolicy()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		FileOperationPlanner cached = CreatePlanner().WithListingCache(TimeSpan.FromSeconds(1));

		Assert.HasCount(2, cached.PlanRename(parent, "Clicker.razor").Steps);
	}
}
