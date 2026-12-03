namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>
/// Covers the variables of a task: each one that the package defines, the ones a host adds, and what an undefined
/// one does.
/// </summary>
[TestClass]
public sealed class TaskVariableExpanderTests
{
	private static readonly string s_folder = Path.Combine(Path.GetTempPath(), "Project");
	private static readonly string s_file = Path.Combine(s_folder, "src", "Map.Level.lua");

	private static TaskContext Context() => new() { WorkspaceFolderPath = s_folder, FilePath = s_file };

	[TestMethod]
	public void Expand_WorkspaceFolder_IsTheFolder() => Assert.AreEqual(s_folder, TaskVariableExpander.Expand("${workspaceFolder}", Context()).Text);

	[TestMethod]
	public void Expand_WorkspaceFolderBasename_IsTheLastNameOfTheFolder()
	{
		TaskContext context = new() { WorkspaceFolderPath = s_folder + Path.DirectorySeparatorChar };
		Assert.AreEqual("Project", TaskVariableExpander.Expand("${workspaceFolderBasename}", context).Text);
	}

	[TestMethod]
	public void Expand_File_IsTheFile() => Assert.AreEqual(s_file, TaskVariableExpander.Expand("${file}", Context()).Text);

	[TestMethod]
	public void Expand_TheParts_OfTheFile()
	{
		Assert.AreEqual(Path.Combine(s_folder, "src"), TaskVariableExpander.Expand("${fileDirname}", Context()).Text);
		Assert.AreEqual("Map.Level.lua", TaskVariableExpander.Expand("${fileBasename}", Context()).Text);
		Assert.AreEqual("Map.Level", TaskVariableExpander.Expand("${fileBasenameNoExtension}", Context()).Text);
		Assert.AreEqual(".lua", TaskVariableExpander.Expand("${fileExtname}", Context()).Text);
	}

	[TestMethod]
	public void Expand_RelativeFile_IsTheFileRelativeToTheFolder() =>
		Assert.AreEqual(Path.Combine("src", "Map.Level.lua"), TaskVariableExpander.Expand("${relativeFile}", Context()).Text);

	[TestMethod]
	public void Expand_PathSeparator_IsTheSeparatorOfThePlatform() =>
		Assert.AreEqual(Path.DirectorySeparatorChar.ToString(), TaskVariableExpander.Expand("${pathSeparator}", new TaskContext()).Text);

	[TestMethod]
	public void Expand_SeveralVariablesAndText_AreAllReplaced()
	{
		TaskVariableExpansion expansion = TaskVariableExpander.Expand("--in=${fileBasename} --out=${workspaceFolderBasename}.bin", Context());

		Assert.AreEqual("--in=Map.Level.lua --out=Project.bin", expansion.Text);
		Assert.IsTrue(expansion.IsComplete);
	}

	[TestMethod]
	public void Expand_ATextWithNoVariable_IsReturnedAsItIs()
	{
		TaskVariableExpansion expansion = TaskVariableExpander.Expand("plain $text {not} a variable", new TaskContext());

		Assert.AreEqual("plain $text {not} a variable", expansion.Text);
		Assert.IsTrue(expansion.IsComplete);
	}

	[TestMethod]
	public void Expand_AVariableWhoseSourceTheContextLacks_IsUnresolvedAndStaysAsWritten()
	{
		TaskVariableExpansion expansion = TaskVariableExpander.Expand("open ${file} in ${workspaceFolder}", new TaskContext());

		Assert.AreEqual("open ${file} in ${workspaceFolder}", expansion.Text);
		Assert.AreSequenceEqual(["file", "workspaceFolder"], [.. expansion.UnresolvedVariables]);
		Assert.IsFalse(expansion.IsComplete);
	}

	[TestMethod]
	public void Expand_RelativeFileWithNoFolder_IsUnresolved()
	{
		TaskVariableExpansion expansion = TaskVariableExpander.Expand("${relativeFile}", new TaskContext { FilePath = s_file });
		Assert.AreSequenceEqual(["relativeFile"], [.. expansion.UnresolvedVariables]);
	}

	[TestMethod]
	public void Expand_AnUnknownName_IsUnresolved()
	{
		TaskVariableExpansion expansion = TaskVariableExpander.Expand("${nothing} and ${config:tabSize}", Context());
		Assert.AreSequenceEqual(["nothing", "config:tabSize"], [.. expansion.UnresolvedVariables]);
	}

	[TestMethod]
	public void Expand_TheSameUnresolvedNameTwice_IsListedOnce()
	{
		TaskVariableExpansion expansion = TaskVariableExpander.Expand("${a}${b}${a}", new TaskContext());
		Assert.AreSequenceEqual(["a", "b"], [.. expansion.UnresolvedVariables]);
	}

	[TestMethod]
	public void Expand_AnUnclosedVariable_IsText()
	{
		TaskVariableExpansion expansion = TaskVariableExpander.Expand("${file and ${workspaceFolder", Context());

		Assert.AreEqual("${file and ${workspaceFolder", expansion.Text);
		Assert.IsTrue(expansion.IsComplete);
	}

	[TestMethod]
	public void Expand_AVariableWithNoName_IsText()
	{
		TaskVariableExpansion expansion = TaskVariableExpander.Expand("a${}b", Context());

		Assert.AreEqual("a${}b", expansion.Text);
		Assert.IsTrue(expansion.IsComplete);
	}

	[TestMethod]
	public void Expand_AVariableOfTheHost_IsReplaced()
	{
		TaskContext context = new()
		{
			Variables = new Dictionary<string, string> { ["config:tabSize"] = "4", ["target"] = "net8.0" },
		};

		Assert.AreEqual("-t net8.0 --tabs 4", TaskVariableExpander.Expand("-t ${target} --tabs ${config:tabSize}", context).Text);
	}

	[TestMethod]
	public void Expand_AVariableOfTheHost_WinsOverTheOneThePackageDefines()
	{
		TaskContext context = Context() with { Variables = new Dictionary<string, string> { ["file"] = "chosen.lua" } };
		Assert.AreEqual("chosen.lua", TaskVariableExpander.Expand("${file}", context).Text);
	}

	[TestMethod]
	public void Expand_TheValueOfAHostVariable_IsNotExpandedAgain()
	{
		TaskContext context = new()
		{
			Variables = new Dictionary<string, string> { ["a"] = "${b}", ["b"] = "x" },
		};

		Assert.AreEqual("${b}", TaskVariableExpander.Expand("${a}", context).Text);
	}

	[TestMethod]
	public void Expand_AnEnvironmentVariableOfTheContext_IsReadFromTheContext()
	{
		TaskContext context = new() { EnvironmentVariables = new Dictionary<string, string> { ["TASKS_TEST_HOME"] = "/home/me" } };
		Assert.AreEqual("/home/me/bin", TaskVariableExpander.Expand("${env:TASKS_TEST_HOME}/bin", context).Text);
	}

	[TestMethod]
	public void Expand_AnEnvironmentVariableTheContextLacks_IsTheEmptyString()
	{
		TaskContext context = new() { EnvironmentVariables = new Dictionary<string, string>() };

		TaskVariableExpansion expansion = TaskVariableExpander.Expand("[${env:TASKS_TEST_ABSENT}]", context);

		Assert.AreEqual("[]", expansion.Text);
		Assert.IsTrue(expansion.IsComplete);
	}

	[TestMethod]
	public void Expand_AnEnvironmentVariableOfTheProcess_IsReadWhenTheContextHoldsNone()
	{
		string name = $"NICKELONY_TASKS_TEST_{Guid.NewGuid():N}";
		Environment.SetEnvironmentVariable(name, "from the process");

		try
		{
			Assert.AreEqual("from the process", TaskVariableExpander.Expand($"${{env:{name}}}", new TaskContext()).Text);
		}
		finally
		{
			Environment.SetEnvironmentVariable(name, null);
		}
	}

	[TestMethod]
	public void Expand_AnEnvironmentName_ComparesAsTheOperatingSystemDoes()
	{
		TaskContext context = new() { EnvironmentVariables = new Dictionary<string, string> { ["TASKS_TEST_CASE"] = "value" } };

		string expected = OperatingSystem.IsWindows() ? "value" : string.Empty;

		Assert.AreEqual(expected, TaskVariableExpander.Expand("${env:tasks_test_case}", context).Text);
	}

	[TestMethod]
	public void Expand_ANullText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => TaskVariableExpander.Expand(null!, new TaskContext()));

	[TestMethod]
	public void Expand_ANullContext_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => TaskVariableExpander.Expand("text", null!));

	[TestMethod]
	public void Variables_TheDictionaryOfTheCaller_IsCopied()
	{
		Dictionary<string, string> variables = new() { ["a"] = "1" };
		TaskContext context = new() { Variables = variables };

		variables["a"] = "2";

		Assert.AreEqual("1", TaskVariableExpander.Expand("${a}", context).Text);
	}
}
