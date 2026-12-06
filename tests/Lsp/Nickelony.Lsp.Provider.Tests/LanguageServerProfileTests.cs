using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class LanguageServerProfileTests
{
	private static LanguageServerProfile CreateProfile()
	{
		return new()
		{
			LanguageId = "test",
			LanguageDisplayName = "Test",
			ServerDisplayName = "test language server",
			WatchSpecifications = [],
		};
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Names_RejectBlankValues(string blank)
	{
		Assert.ThrowsExactly<ArgumentException>(() => CreateProfile() with { LanguageId = blank });
		Assert.ThrowsExactly<ArgumentException>(() => CreateProfile() with { LanguageDisplayName = blank });
		Assert.ThrowsExactly<ArgumentException>(() => CreateProfile() with { ServerDisplayName = blank });
	}

	[TestMethod]
	public void Names_RejectNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { LanguageId = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { LanguageDisplayName = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { ServerDisplayName = null! });
	}

	[TestMethod]
	public void WatchSpecifications_AreCopiedOnAssignment()
	{
		var specifications = new List<FileWatchSpecification> { new("*.one", IncludeSubdirectories: true) };

		LanguageServerProfile profile = CreateProfile() with { WatchSpecifications = specifications };

		specifications.Add(new FileWatchSpecification("*.two", IncludeSubdirectories: true));

		Assert.HasCount(1, profile.WatchSpecifications);
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { WatchSpecifications = null! });
	}

	[TestMethod]
	public void ConfigurationFileNames_DefaultToNoneAndAreCopiedOnAssignment()
	{
		Assert.IsEmpty(CreateProfile().ConfigurationFileNames);

		var names = new List<string> { ".rc" };

		LanguageServerProfile profile = CreateProfile() with { ConfigurationFileNames = names };

		names.Add("other.json");

		Assert.AreSequenceEqual([".rc"], profile.ConfigurationFileNames);
	}

	[TestMethod]
	public void ConfigurationFileNames_RejectNullAndAnEntryThatIsNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { ConfigurationFileNames = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { ConfigurationFileNames = [".rc", null!] });
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	[DataRow(".")]
	[DataRow("..")]
	[DataRow("dir/.rc")]
	public void ConfigurationFileNames_RejectAnEntryThatIsNoFileName(string entry) =>
		Assert.ThrowsExactly<ArgumentException>(() => CreateProfile() with { ConfigurationFileNames = [".rc", entry] });

	[TestMethod]
	public void ServerLineTerminators_DefaultToTheStandardSetAndRejectAnUndefinedMode()
	{
		Assert.AreEqual(LineTerminatorMode.Standard, CreateProfile().ServerLineTerminators);

		Assert.AreEqual(
			LineTerminatorMode.Unicode,
			(CreateProfile() with { ServerLineTerminators = LineTerminatorMode.Unicode }).ServerLineTerminators
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CreateProfile() with { ServerLineTerminators = (LineTerminatorMode)99 });
	}

	[TestMethod]
	public void LanguageIdsByExtension_DefaultToNoneSoEveryDocumentOpensWithTheProfilesLanguageId()
	{
		LanguageServerProfile profile = CreateProfile();

		Assert.IsEmpty(profile.LanguageIdsByExtension);
		Assert.AreEqual("test", profile.GetLanguageId(DocumentUri.FromLocalPath(TestPaths.Script("a.lua"))));
	}

	[TestMethod]
	[DataRow("a.vb", "vb")]
	[DataRow("A.VB", "vb")]
	[DataRow("a.cs", "csharp")]
	[DataRow("a.txt", "test")]
	[DataRow("a", "test")]
	[DataRow("a.cs.vb", "vb")]
	public void LanguageIdsByExtension_ChooseTheIdentifierOfTheExtensionAndFallBackToTheProfilesLanguageId(string fileName, string expected)
	{
		LanguageServerProfile profile = CreateProfile() with
		{
			LanguageIdsByExtension = new Dictionary<string, string> { [".vb"] = "vb", [".cs"] = "csharp" },
		};

		Assert.AreEqual(expected, profile.GetLanguageId(DocumentUri.FromLocalPath(TestPaths.Script(fileName))));
	}

	[TestMethod]
	public void LanguageIdsByExtension_ReadTheNameOfADocumentThatIsNoFileWithoutItsQuery()
	{
		LanguageServerProfile profile = CreateProfile() with { LanguageIdsByExtension = new Dictionary<string, string> { [".vb"] = "vb" } };

		Assert.AreEqual("vb", profile.GetLanguageId(DocumentUri.Untitled("Untitled-1.vb")));
		Assert.AreEqual("test", profile.GetLanguageId(DocumentUri.Untitled("Untitled-1")));
	}

	[TestMethod]
	public void LanguageIdsByExtension_AreCopiedOnAssignment()
	{
		var map = new Dictionary<string, string> { [".vb"] = "vb" };

		LanguageServerProfile profile = CreateProfile() with { LanguageIdsByExtension = map };

		map[".cs"] = "csharp";

		Assert.HasCount(1, profile.LanguageIdsByExtension);
	}

	[TestMethod]
	public void LanguageIdsByExtension_RejectNullAndANullKeyOrValue()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { LanguageIdsByExtension = null! });

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			CreateProfile() with
			{
				LanguageIdsByExtension = new Dictionary<string, string> { [".vb"] = null! },
			}
		);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow(".")]
	[DataRow("vb")]
	[DataRow("*.vb")]
	[DataRow(".d.ts")]
	[DataRow(". vb")]
	[DataRow(".v/b")]
	public void LanguageIdsByExtension_RejectAKeyThatIsNoExtensionWithItsDot(string key)
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			CreateProfile() with
			{
				LanguageIdsByExtension = new Dictionary<string, string> { [key] = "vb" },
			}
		);
	}

	[TestMethod]
	public void LanguageIdsByExtension_RejectABlankValueAndKeysThatDifferOnlyInCase()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			CreateProfile() with
			{
				LanguageIdsByExtension = new Dictionary<string, string> { [".vb"] = " " },
			}
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			CreateProfile() with
			{
				LanguageIdsByExtension = new Dictionary<string, string> { [".vb"] = "vb", [".VB"] = "vb" },
			}
		);
	}

	[TestMethod]
	public void DocumentSchemes_DefaultToFileAlone() => Assert.AreSequenceEqual(["file"], CreateProfile().DocumentSchemes);

	[TestMethod]
	public void DocumentSchemes_AreCopiedOnAssignmentAndStoredOnceInLowercase()
	{
		var schemes = new List<string> { "File", "UNTITLED", "untitled", "vscode-notebook-cell" };

		LanguageServerProfile profile = CreateProfile() with { DocumentSchemes = schemes };

		schemes.Add("git");

		Assert.AreSequenceEqual(["file", "untitled", "vscode-notebook-cell"], profile.DocumentSchemes);
	}

	[TestMethod]
	public void DocumentSchemes_RejectNullAndAnEntryThatIsNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { DocumentSchemes = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { DocumentSchemes = ["file", null!] });
	}

	[TestMethod]
	[DataRow("")]
	[DataRow(" ")]
	[DataRow("untitled:")]
	[DataRow("un titled")]
	[DataRow("1scheme")]
	[DataRow("a:b")]
	[DataRow("c", DisplayName = "A one-letter scheme is the drive of a Windows path")]
	public void DocumentSchemes_RejectAnEmptyListAndAnEntryThatIsNoScheme(string entry)
	{
		Assert.ThrowsExactly<ArgumentException>(() => CreateProfile() with { DocumentSchemes = [] });
		Assert.ThrowsExactly<ArgumentException>(() => CreateProfile() with { DocumentSchemes = ["file", entry] });
	}

	[TestMethod]
	public void Launch_DefaultsToTheDefaultStdioOptionsAndRejectsNull()
	{
		Assert.AreSame(LanguageServerLaunchOptions.Default, CreateProfile().Launch);
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { Launch = null! });
	}

	[TestMethod]
	public void Launch_OverridesOneSettingWithAWithExpressionAndKeepsTheOthers()
	{
		LanguageServerProfile packaged = CreateProfile() with { Launch = LanguageServerLaunchOptions.Default with { ArgumentList = ["--stdio"] } };

		LanguageServerProfile hosted = packaged with
		{
			Launch = packaged.Launch with { EnvironmentVariables = new Dictionary<string, string> { ["LOG_LEVEL"] = "debug" } },
		};

		Assert.AreSequenceEqual(["--stdio"], hosted.Launch.ArgumentList);
		Assert.AreEqual("debug", hosted.Launch.EnvironmentVariables["LOG_LEVEL"]);
		Assert.IsEmpty(packaged.Launch.EnvironmentVariables);
	}

	[TestMethod]
	public void Hooks_DefaultToTheHooksOfALanguageWithoutConfigurationFiles()
	{
		LanguageServerProfile profile = CreateProfile();
		Assert.IsFalse(profile.Hooks.IsConfigurationPath("any.file"));
	}

	[TestMethod]
	public void Hooks_RejectNull() => Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { Hooks = null! });

	[TestMethod]
	public void ClientCapabilities_RejectNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => CreateProfile() with { ClientCapabilities = null! });

	[TestMethod]
	public void DiagnosticMappingPolicy_DefaultsToTheDefaultPolicyAndNullStaysTheExplicitOptOut()
	{
		Assert.AreSame(DiagnosticMappingPolicy.Default, CreateProfile().DiagnosticMappingPolicy);
		Assert.IsNull((CreateProfile() with { DiagnosticMappingPolicy = null }).DiagnosticMappingPolicy);
	}

	[TestMethod]
	public void ResponsivenessProbe_DefaultsToTheUnknownRequestAndNullStaysTheExplicitOptOut()
	{
		Assert.AreSame(ResponsivenessProbe.UnknownRequest, CreateProfile().ResponsivenessProbe);
		Assert.IsNull((CreateProfile() with { ResponsivenessProbe = null }).ResponsivenessProbe);
	}

	[TestMethod]
	public void FailureMessages_DefaultToSentencesThatNameTheServerAndTheLanguage()
	{
		LanguageServerProfile profile = CreateProfile();

		Assert.Contains("test language server", profile.TransientStartupFailureMessage);
		Assert.Contains("Test language features", profile.TransientStartupFailureMessage);
		Assert.Contains("test language server", profile.PersistentStartupFailureMessage);
		Assert.Contains("test language server", profile.ClientUnavailableFailureMessage);
		Assert.IsNull(profile.RestartLimitReachedFailureMessage);
	}

	[TestMethod]
	public void FailureMessages_ThePersistentDefaultSaysTheServerCanBeRestarted() =>
		Assert.Contains("until the server is restarted or the provider is recreated", CreateProfile().PersistentStartupFailureMessage);

	[TestMethod]
	public void FailureMessages_AnExplicitValueReplacesTheDefault()
	{
		LanguageServerProfile profile = CreateProfile() with
		{
			TransientStartupFailureMessage = "custom",
			PersistentStartupFailureMessage = "custom persistent",
			ClientUnavailableFailureMessage = "custom client",
			RestartLimitReachedFailureMessage = "custom restarts",
		};

		Assert.AreEqual("custom", profile.TransientStartupFailureMessage);
		Assert.AreEqual("custom persistent", profile.PersistentStartupFailureMessage);
		Assert.AreEqual("custom client", profile.ClientUnavailableFailureMessage);
		Assert.AreEqual("custom restarts", profile.RestartLimitReachedFailureMessage);
	}

	[TestMethod]
	public void FailureMessages_ANullValueSelectsTheDefaultAgain()
	{
		LanguageServerProfile defaults = CreateProfile();

		LanguageServerProfile profile = defaults with
		{
			TransientStartupFailureMessage = null,
			PersistentStartupFailureMessage = null,
			ClientUnavailableFailureMessage = null,
			RestartLimitReachedFailureMessage = null,
		};

		Assert.AreEqual(defaults.TransientStartupFailureMessage, profile.TransientStartupFailureMessage);
		Assert.AreEqual(defaults.PersistentStartupFailureMessage, profile.PersistentStartupFailureMessage);
		Assert.AreEqual(defaults.ClientUnavailableFailureMessage, profile.ClientUnavailableFailureMessage);
		Assert.IsNull(profile.RestartLimitReachedFailureMessage);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void FailureMessages_ABlankValueIsRefusedBecauseItSuppressesNothing(string blank)
	{
		Assert.ThrowsExactly<ArgumentException>(() => CreateProfile() with { TransientStartupFailureMessage = blank });
		Assert.ThrowsExactly<ArgumentException>(() => CreateProfile() with { PersistentStartupFailureMessage = blank });
		Assert.ThrowsExactly<ArgumentException>(() => CreateProfile() with { ClientUnavailableFailureMessage = blank });
		Assert.ThrowsExactly<ArgumentException>(() => CreateProfile() with { RestartLimitReachedFailureMessage = blank });
	}
}
