namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class LanguageServerLaunchOptionsTests
{
	// The setters accept null without a nullable warning, and the getters never return it. The helper keeps the assigned null out of the
	// flow state of the reads in the test.
	private static LanguageServerLaunchOptions WithNullCollections() =>
		LanguageServerLaunchOptions.Default with
		{
			ArgumentList = null,
			EnvironmentVariables = null,
		};

	[TestMethod]
	public void Default_HasTheDocumentedDefaults()
	{
		LanguageServerLaunchOptions defaults = LanguageServerLaunchOptions.Default;

		Assert.IsEmpty(defaults.ArgumentList);
		Assert.IsNull(defaults.WorkingDirectory);
		Assert.IsEmpty(defaults.EnvironmentVariables);
		Assert.AreSame(StringComparer.Ordinal, defaults.EnvironmentVariableNameComparer);
		Assert.IsNull(defaults.ChildProcessLifetimeGuardFactory);
	}

	[TestMethod]
	public void ArgumentListAndEnvironmentVariables_AreCopiedAndNormalized()
	{
		var arguments = new List<string> { "--log=debug" };
		var variables = new Dictionary<string, string> { ["VAR"] = "value" };

		LanguageServerLaunchOptions configured = LanguageServerLaunchOptions.Default with
		{
			ArgumentList = arguments,
			EnvironmentVariables = variables,
		};

		arguments.Add("--appended-after-assignment");
		variables["VAR"] = "changed-after-assignment";

		Assert.HasCount(1, configured.ArgumentList);
		Assert.AreEqual("--log=debug", configured.ArgumentList[0]);
		Assert.AreEqual("value", configured.EnvironmentVariables["VAR"]);

		LanguageServerLaunchOptions nulled = WithNullCollections();

		Assert.IsEmpty(nulled.ArgumentList);
		Assert.IsEmpty(nulled.EnvironmentVariables);
	}

	[TestMethod]
	public void ArgumentListWithNullEntry_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => LanguageServerLaunchOptions.Default with { ArgumentList = ["--log=debug", null!] });

	[TestMethod]
	public void EnvironmentVariablesWithCasingOnlyDuplicates_UseTheConfiguredComparer()
	{
		var variables = new Dictionary<string, string> { ["VAR"] = "first", ["var"] = "second" };

		// The default ordinal comparer is host-neutral, so the two spellings stay distinct variables.
		LanguageServerLaunchOptions caseSensitive = LanguageServerLaunchOptions.Default with
		{
			EnvironmentVariables = variables,
		};

		Assert.HasCount(2, caseSensitive.EnvironmentVariables);

		// A host on a case-insensitive platform opts in explicitly, which rejects sibling entries that differ only
		// in casing instead of letting one silently overwrite the other in the child process environment.
		Assert.ThrowsExactly<ArgumentException>(() =>
			LanguageServerLaunchOptions.Default with
			{
				EnvironmentVariableNameComparer = StringComparer.OrdinalIgnoreCase,
				EnvironmentVariables = variables,
			}
		);

		// The comparer re-validates variables that were assigned before it, so the assignment order cannot change the outcome.
		Assert.ThrowsExactly<ArgumentException>(() =>
			LanguageServerLaunchOptions.Default with
			{
				EnvironmentVariables = variables,
				EnvironmentVariableNameComparer = StringComparer.OrdinalIgnoreCase,
			}
		);
	}

	[TestMethod]
	public void WorkingDirectory_RejectsBlankValues()
	{
		Assert.ThrowsExactly<ArgumentException>(() => LanguageServerLaunchOptions.Default with { WorkingDirectory = " " });

		Assert.AreEqual(
			TestPaths.Root,
			(LanguageServerLaunchOptions.Default with { WorkingDirectory = TestPaths.Root }).WorkingDirectory
		);
	}

	[TestMethod]
	public void EnvironmentVariableNameComparer_RejectsNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LanguageServerLaunchOptions.Default with { EnvironmentVariableNameComparer = null! });
}
