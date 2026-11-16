namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>Verifies the reading of the <c>env -0</c> output that a login shell writes.</summary>
[TestClass]
public sealed class LoginShellEnvironmentParserTests
{
	private static string Env(params string[] entries) => string.Concat(entries.Select(entry => entry + '\0'));

	[TestMethod]
	public void Parse_OfNulSeparatedEntries_ReturnsTheVariables()
	{
		Dictionary<string, string> variables = LoginShellEnvironmentParser.Parse(
			Env("PATH=/opt/homebrew/bin:/usr/bin", "DOTNET_ROOT=/usr/local/share/dotnet", "EMPTY=")
		);

		Assert.AreEqual("/opt/homebrew/bin:/usr/bin", variables["PATH"]);
		Assert.AreEqual("/usr/local/share/dotnet", variables["DOTNET_ROOT"]);
		Assert.AreEqual(string.Empty, variables["EMPTY"]);
	}

	[TestMethod]
	public void Parse_OfAValueWithLineTerminatorsAndEqualsSigns_KeepsTheWholeValue()
	{
		Dictionary<string, string> variables = LoginShellEnvironmentParser.Parse(Env("MULTI=first\nsecond=still the value\r\nthird"));
		Assert.AreEqual("first\nsecond=still the value\r\nthird", variables["MULTI"]);
	}

	[TestMethod]
	public void Parse_OfTheVariablesAShellSetsForItself_SkipsThem()
	{
		Dictionary<string, string> variables = LoginShellEnvironmentParser.Parse(
			Env(
				"_=/usr/bin/env",
				"SHLVL=2",
				"PWD=/",
				"OLDPWD=/tmp",
				"TERM=xterm",
				"TERM_PROGRAM=Apple_Terminal",
				"TERM_SESSION_ID=1",
				"PS1=$ ",
				"PS2=> ",
				"HOME=/Users/a"
			)
		);

		Assert.AreSequenceEqual(["HOME"], [.. variables.Keys]);
	}

	[TestMethod]
	public void Parse_OfTheVariablesTheReadSetsForTheShell_SkipsThem()
	{
		Dictionary<string, string> variables = LoginShellEnvironmentParser.Parse(
			Env(
				$"{LoginShellEnvironmentParser.EnvironmentFileVariable}=/tmp/a",
				$"{LoginShellEnvironmentParser.ErrorFileVariable}=/tmp/b",
				"VSCODE_RESOLVING_ENVIRONMENT=1",
				"INTELLIJ_ENVIRONMENT_READER=1",
				"LANG=en_US.UTF-8"
			)
		);

		Assert.AreSequenceEqual(["LANG"], [.. variables.Keys]);
	}

	[TestMethod]
	public void Parse_OfAnExportedFunctionOrAMalformedEntry_SkipsIt()
	{
		Dictionary<string, string> variables = LoginShellEnvironmentParser.Parse(
			Env("BASH_FUNC_ll%%=() { ls -l; }", "=novalue", "novalue", "9LIVES=1", "bad-name=1", "GOOD_1=1")
		);

		Assert.AreSequenceEqual(["GOOD_1"], [.. variables.Keys]);
	}

	[TestMethod]
	public void Parse_OfAnEmptyText_ReturnsNoVariables() => Assert.IsEmpty(LoginShellEnvironmentParser.Parse(string.Empty));

	[TestMethod]
	public void Parse_OfANameThatRepeats_KeepsTheLastValue() =>
		Assert.AreEqual("second", LoginShellEnvironmentParser.Parse(Env("A=first", "A=second"))["A"]);

	[TestMethod]
	public void Parse_ComparesNamesByCase()
	{
		Dictionary<string, string> variables = LoginShellEnvironmentParser.Parse(Env("Path=a", "PATH=b"));
		Assert.HasCount(2, variables);
	}
}
