using System.Reflection;
using System.Text.Json;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>Covers the profile that the factory creates for a language.</summary>
[TestClass]
public sealed class RoslynLanguageServerProfileFactoryTests
{
	private static readonly string s_workspaceRoot = Path.Combine(Path.GetTempPath(), "ls-roslyn-factory-tests-" + Guid.NewGuid().ToString("N"));

	public static string GetLanguageDisplayName(MethodInfo methodInfo, object[] values) => $"{methodInfo.Name} ({values[0]})";

	[TestMethod]
	public void Create_CopiesTheWatchSpecificationsOfTheDescriptor()
	{
		var specifications = new List<FileWatchSpecification> { new("*.one", IncludeSubdirectories: true) };

		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(
			new RoslynLanguageDescriptor(
				LanguageId: "one",
				DisplayName: "One",
				SourceFileExtension: ".one",
				ProjectFileExtension: ".oneproj",
				WatchSpecifications: specifications
			)
		);

		int composedCount = profile.WatchSpecifications.Count;

		specifications.Add(new FileWatchSpecification("*.two", IncludeSubdirectories: true));

		Assert.AreEqual("*.one", profile.WatchSpecifications[0].Filter);
		Assert.HasCount(composedCount, profile.WatchSpecifications);
	}

	[TestMethod]
	[DynamicData(
		nameof(TestRoslynLanguages.ShippedLanguageRows),
		typeof(TestRoslynLanguages),
		DynamicDataDisplayName = nameof(GetLanguageDisplayName)
	)]
	public void Create_FollowsTheLanguagePatternsWithTheSharedBuildInputs(RoslynLanguage language)
	{
		IReadOnlyList<FileWatchSpecification> languagePatterns = RoslynLanguageDescriptor.For(language).WatchSpecifications;

		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(language);

		Assert.AreSequenceEqual(WorkspaceConventions.ComposeWatchSpecifications(languagePatterns), profile.WatchSpecifications);
		Assert.IsGreaterThan(languagePatterns.Count, profile.WatchSpecifications.Count);
	}

	[TestMethod]
	[DynamicData(
		nameof(TestRoslynLanguages.ShippedLanguageRows),
		typeof(TestRoslynLanguages),
		DynamicDataDisplayName = nameof(GetLanguageDisplayName)
	)]
	public void Create_ProbesAnUnresponsiveServerWithTheReservedRequest(RoslynLanguage language) =>
		Assert.AreSame(ResponsivenessProbe.UnknownRequest, RoslynLanguageServerProfileFactory.Create(language).ResponsivenessProbe);

	[TestMethod]
	[DynamicData(
		nameof(TestRoslynLanguages.ShippedLanguageRows),
		typeof(TestRoslynLanguages),
		DynamicDataDisplayName = nameof(GetLanguageDisplayName)
	)]
	public void Create_CountsTheLinesTheWayRoslynDoes(RoslynLanguage language) =>
		Assert.AreEqual(LineTerminatorMode.Unicode, RoslynLanguageServerProfileFactory.Create(language).ServerLineTerminators);

	[TestMethod]
	[DynamicData(
		nameof(TestRoslynLanguages.ShippedLanguageRows),
		typeof(TestRoslynLanguages),
		DynamicDataDisplayName = nameof(GetLanguageDisplayName)
	)]
	public void Create_ServesFileDocumentsOnly(RoslynLanguage language) =>
		Assert.AreSequenceEqual(["file"], RoslynLanguageServerProfileFactory.Create(language).DocumentSchemes);

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Create_WithABlankLanguageIdOrDisplayName_Throws(string blank)
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			RoslynLanguageServerProfileFactory.Create(
				new RoslynLanguageDescriptor(
					LanguageId: blank,
					DisplayName: "Name",
					SourceFileExtension: ".src",
					ProjectFileExtension: ".proj",
					WatchSpecifications: []
				)
			)
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			RoslynLanguageServerProfileFactory.Create(
				new RoslynLanguageDescriptor(
					LanguageId: "id",
					DisplayName: blank,
					SourceFileExtension: ".src",
					ProjectFileExtension: ".proj",
					WatchSpecifications: []
				)
			)
		);
	}

	[TestMethod]
	public void Create_ForOneLanguage_OpensEveryDocumentAsThatLanguage()
	{
		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(RoslynLanguage.VisualBasic);

		Assert.AreEqual("vb", profile.LanguageId);
		Assert.AreEqual("Visual Basic", profile.LanguageDisplayName);
		Assert.AreEqual("vb", Assert.ContainsSingle(profile.LanguageIdsByExtension).Value);
		Assert.AreEqual(".vb", profile.LanguageIdsByExtension.Keys.Single());
	}

	[TestMethod]
	public void Create_ForBothLanguages_ChoosesTheLanguageIdOfEachDocumentByItsExtension()
	{
		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.CreateForLanguages([RoslynLanguage.CSharp, RoslynLanguage.VisualBasic]);

		Assert.AreEqual("csharp", profile.LanguageId);
		Assert.AreEqual("C# and Visual Basic", profile.LanguageDisplayName);
		Assert.AreEqual("csharp", profile.LanguageIdsByExtension[".cs"]);
		Assert.AreEqual("vb", profile.LanguageIdsByExtension[".vb"]);
		Assert.AreEqual("vb", profile.LanguageIdsByExtension[".VB"]);
		Assert.HasCount(2, profile.LanguageIdsByExtension);
	}

	[TestMethod]
	public void Create_ForBothLanguages_WatchesTheSourceAndProjectFilesOfEachBeforeTheSharedBuildInputs()
	{
		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.CreateForLanguages([RoslynLanguage.VisualBasic, RoslynLanguage.CSharp]);

		Assert.AreEqual("vb", profile.LanguageId);

		Assert.AreSequenceEqual(
			["*.vb", "*.vbproj", "*.cs", "*.csproj"],
			profile.WatchSpecifications.Take(4).Select(specification => specification.Filter)
		);

		Assert.AreSequenceEqual(WorkspaceConventions.ComposeWatchSpecifications([]), profile.WatchSpecifications.Skip(4));
	}

	[TestMethod]
	public void Create_ForALanguageListedTwice_CountsItOnce()
	{
		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.CreateForLanguages([RoslynLanguage.CSharp, RoslynLanguage.CSharp]);

		Assert.AreEqual("C#", profile.LanguageDisplayName);
		Assert.HasCount(1, profile.LanguageIdsByExtension);
	}

	[TestMethod]
	public void Create_WithNoLanguageOrAnUndefinedOne_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => RoslynLanguageServerProfileFactory.CreateForLanguages(null!));
		Assert.ThrowsExactly<ArgumentException>(() => RoslynLanguageServerProfileFactory.CreateForLanguages([]));

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			RoslynLanguageServerProfileFactory.CreateForLanguages([RoslynLanguage.CSharp, (RoslynLanguage)99])
		);
	}

	[TestMethod]
	public void Create_WithAnUndefinedLanguage_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RoslynLanguageServerProfileFactory.Create((RoslynLanguage)99));

	[TestMethod]
	[DynamicData(
		nameof(TestRoslynLanguages.ShippedLanguageRows),
		typeof(TestRoslynLanguages),
		DynamicDataDisplayName = nameof(GetLanguageDisplayName)
	)]
	public void Create_NamesTheLanguageInTheFailureMessages(RoslynLanguage language)
	{
		string display = RoslynLanguageDescriptor.For(language).DisplayName;

		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(language);

		Assert.AreEqual(
			$"The configured Roslyn language server failed to start, so {display} language features stay unavailable until a start succeeds. The provider retries automatically when {display} language features are requested again.",
			profile.TransientStartupFailureMessage
		);

		Assert.AreEqual(
			$"The configured Roslyn language server failed to start repeatedly, so {display} language features are now disabled until the server is restarted or the provider is recreated.",
			profile.PersistentStartupFailureMessage
		);

		Assert.AreEqual(
			$"The Roslyn language server executable is unavailable, so {display} language features are disabled until the provider is recreated with a valid executable path.",
			profile.ClientUnavailableFailureMessage
		);
	}

	[TestMethod]
	public void Create_AdvertisesPullDiagnosticsAndTheRoslynCodeActionKinds()
	{
		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp);

		Assert.AreSame(RoslynLanguageServerProfileFactory.ClientCapabilities, profile.ClientCapabilities);

		// The Roslyn language server is pull-oriented: the client advertises textDocument/diagnostic and the workspace-level refresh, so the
		// server prefers the pull model and re-queries on a project change.
		Assert.IsTrue(profile.ClientCapabilities.SupportsPullDiagnostics);

		// The kinds mirror the quickfix, refactor and source kinds the server serves; the provider maps kinds as opaque strings.
		Assert.AreSequenceEqual(
			[
				"",
				"quickfix",
				"refactor",
				"refactor.extract",
				"refactor.inline",
				"refactor.rewrite",
				"source",
				"source.organizeImports",
				"source.fixAll",
			],

			[.. profile.ClientCapabilities.CodeActionKinds]
		);
	}

	[TestMethod]
	public void Create_AddsNoTokenTypeOrModifierToTheSharedLegend()
	{
		// The shared legend is pinned by the provider framework tests, so the profile keeps it by adding nothing to it.
		Assert.IsEmpty(RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp).ClientCapabilities.ExtraSemanticTokenModifiers);
	}

	[TestMethod]
	public void Create_WiresTheLaunchArgumentsAndTheHandshakeHooksFromTheSessionOptions()
	{
		var sessionOptions = new RoslynLanguageServerOptions { MaxAutoLoadProjects = 200, ShowCompletionItemsFromUnimportedNamespaces = false };

		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp, sessionOptions);

		// A dropped registration would otherwise only surface in the opt-in integration tests.
		Assert.AreSequenceEqual([.. ServerArgumentsBuilder.Build(sessionOptions)], [.. profile.Launch.ArgumentList]);

		Assert.AreEqual(
			JsonSerializer.SerializeToElement(InitializationOptionsBuilder.Build(sessionOptions)).GetRawText(),
			JsonSerializer.SerializeToElement(profile.Hooks.InitializationOptionsFactory()).GetRawText()
		);

		Assert.AreEqual(
			JsonSerializer.SerializeToElement(SettingsBuilder.Build(sessionOptions)).GetRawText(),
			JsonSerializer.SerializeToElement(profile.Hooks.SettingsFactory()).GetRawText()
		);
	}

	[TestMethod]
	public void Create_NeverTreatsAWorkspaceFileAsAConfigurationFile()
	{
		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp);

		Assert.IsFalse(profile.Hooks.IsConfigurationPath(Path.Combine(s_workspaceRoot, "Directory.Build.props")));
		Assert.IsFalse(profile.Hooks.IsConfigurationPath(Path.Combine(s_workspaceRoot, "global.json")));
	}
}
