namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>Covers the checks and the copies of a task definition.</summary>
[TestClass]
public sealed class TaskDefinitionTests
{
	[TestMethod]
	public void Name_Blank_Throws() => Assert.ThrowsExactly<ArgumentException>(() => _ = new TaskDefinition { Name = " ", Command = "tool" });

	[TestMethod]
	public void Name_Null_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => _ = new TaskDefinition { Name = null!, Command = "tool" });

	[TestMethod]
	public void Command_Blank_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => _ = new TaskDefinition { Name = "check", Command = string.Empty });

	[TestMethod]
	public void Command_Null_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new TaskDefinition { Name = "check", Command = null! });

	[TestMethod]
	public void Defaults_HoldNoArgumentNoEnvironmentNoMatcherAndNoBackground()
	{
		var task = new TaskDefinition { Name = "check", Command = "tool" };

		Assert.IsEmpty(task.ArgumentList);
		Assert.IsEmpty(task.EnvironmentVariables);
		Assert.IsEmpty(task.Matchers);
		Assert.IsNull(task.WorkingFolderPath);
		Assert.IsFalse(task.IsBackground);
	}

	[TestMethod]
	public void ArgumentList_ANullEntry_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			_ = new TaskDefinition
			{
				Name = "check",
				Command = "tool",
				ArgumentList = ["a", null!],
			}
		);
	}

	[TestMethod]
	public void Matchers_ANullEntry_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			_ = new TaskDefinition
			{
				Name = "check",
				Command = "tool",
				Matchers = [null!],
			}
		);
	}

	[TestMethod]
	public void Collections_OfTheCaller_AreCopied()
	{
		List<string> arguments = ["a"];
		Dictionary<string, string> environment = new() { ["K"] = "v" };
		List<ProblemMatcher> matchers = [TestMatchers.Flat()];

		var task = new TaskDefinition
		{
			Name = "check",
			Command = "tool",
			ArgumentList = arguments,
			EnvironmentVariables = environment,
			Matchers = matchers,
		};

		arguments.Add("b");
		environment["K"] = "changed";
		matchers.Clear();

		Assert.HasCount(1, task.ArgumentList);
		Assert.AreEqual("v", task.EnvironmentVariables["K"]);
		Assert.HasCount(1, task.Matchers);
	}
}
