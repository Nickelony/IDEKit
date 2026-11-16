namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>Verifies how the variables of a login shell join the environment of the process.</summary>
[TestClass]
public sealed class LoginShellEnvironmentMergerTests
{
	private static IReadOnlyDictionary<string, string> Merge(Dictionary<string, string> current, Dictionary<string, string> fromShell) =>
		LoginShellEnvironmentMerger.Merge(current, fromShell, ':');

	[TestMethod]
	public void Merge_OfAVariableTheProcessLacks_AddsIt()
	{
		IReadOnlyDictionary<string, string> changes = Merge([], new Dictionary<string, string> { ["DOTNET_ROOT"] = "/usr/local/share/dotnet" });
		Assert.AreEqual("/usr/local/share/dotnet", changes["DOTNET_ROOT"]);
	}

	[TestMethod]
	public void Merge_OfAVariableTheShellSetsDifferently_TakesTheValueOfTheShell()
	{
		IReadOnlyDictionary<string, string> changes = Merge(
			new Dictionary<string, string> { ["LANG"] = "C" },
			new Dictionary<string, string> { ["LANG"] = "en_US.UTF-8" }
		);

		Assert.AreEqual("en_US.UTF-8", changes["LANG"]);
	}

	[TestMethod]
	public void Merge_OfAVariableThatAlreadyHasTheValue_LeavesItOut()
	{
		IReadOnlyDictionary<string, string> changes = Merge(
			new Dictionary<string, string> { ["LANG"] = "en_US.UTF-8" },
			new Dictionary<string, string> { ["LANG"] = "en_US.UTF-8" }
		);

		Assert.IsEmpty(changes);
	}

	[TestMethod]
	public void Merge_OfAVariableOnlyTheProcessHas_LeavesItAlone()
	{
		IReadOnlyDictionary<string, string> changes = Merge(
			new Dictionary<string, string> { ["ONLY_HERE"] = "1" },
			new Dictionary<string, string> { ["OTHER"] = "2" }
		);

		Assert.AreSequenceEqual(["OTHER"], [.. changes.Keys]);
	}

	[TestMethod]
	public void Merge_OfThePath_PutsTheEntriesOfTheShellFirstAndKeepsTheOnesOfTheProcess()
	{
		IReadOnlyDictionary<string, string> changes = Merge(
			new Dictionary<string, string> { ["PATH"] = "/usr/bin:/bin:/Applications/Host.app/Contents/MacOS" },
			new Dictionary<string, string> { ["PATH"] = "/opt/homebrew/bin:/usr/local/share/dotnet:/usr/bin:/bin" }
		);

		Assert.AreEqual("/opt/homebrew/bin:/usr/local/share/dotnet:/usr/bin:/bin:/Applications/Host.app/Contents/MacOS", changes["PATH"]);
	}

	[TestMethod]
	public void Merge_OfAPathThatHoldsEmptyAndRepeatedEntries_DropsThem()
	{
		IReadOnlyDictionary<string, string> changes = Merge(
			new Dictionary<string, string> { ["PATH"] = "/usr/bin::/usr/bin" },
			new Dictionary<string, string> { ["PATH"] = "/a:/a:" }
		);

		Assert.AreEqual("/a:/usr/bin", changes["PATH"]);
	}

	[TestMethod]
	public void Merge_OfAPathTheProcessLacks_TakesThePathOfTheShell()
	{
		IReadOnlyDictionary<string, string> changes = Merge([], new Dictionary<string, string> { ["PATH"] = "/a:/b" });
		Assert.AreEqual("/a:/b", changes["PATH"]);
	}

	[TestMethod]
	public void Merge_OfAPathThatNeedsNoChange_LeavesItOut()
	{
		IReadOnlyDictionary<string, string> changes = Merge(
			new Dictionary<string, string> { ["PATH"] = "/a:/b" },
			new Dictionary<string, string> { ["PATH"] = "/a:/b" }
		);

		Assert.IsEmpty(changes);
	}

	[TestMethod]
	public void Merge_UsesTheSeparatorItIsGiven()
	{
		IReadOnlyDictionary<string, string> changes = LoginShellEnvironmentMerger.Merge(
			new Dictionary<string, string> { ["PATH"] = @"C:\a;C:\c" },
			new Dictionary<string, string> { ["PATH"] = @"C:\b;C:\a" },
			';'
		);

		Assert.AreEqual(@"C:\b;C:\a;C:\c", changes["PATH"]);
	}
}
