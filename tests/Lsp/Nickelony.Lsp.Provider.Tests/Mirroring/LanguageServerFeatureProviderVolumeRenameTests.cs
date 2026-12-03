namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers a case-only rename in a provider whose identity declares volumes with different case rules.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderVolumeRenameTests
{
	private const string Content = "line one";

	private static readonly string s_workspaceRoot = Path.Combine(Path.GetTempPath(), "ls-provider-volumes-" + Guid.NewGuid().ToString("N"));
	private static readonly string s_sensitiveVolume = Path.Combine(s_workspaceRoot, "cs");
	private static readonly string s_insensitiveVolume = Path.Combine(s_workspaceRoot, "ci");

	private static readonly TimeSpan s_waitTimeout = TimeSpan.FromSeconds(2);

	// One case-insensitive default and one declared case-sensitive volume, and the other way round, so each pairing has a volume of each kind.
	private static LanguageServerFeatureProviderOptions SensitiveVolumeBelowInsensitiveDefault { get; } =
		LanguageServerFeatureProviderOptions.Default with
		{
			IdentityPolicy = new DocumentIdentityPolicy
			{
				DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,
				VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [s_sensitiveVolume] = LocalPathComparisonPolicy.CaseSensitive },
			},
		};

	private static LanguageServerFeatureProviderOptions InsensitiveVolumeBelowSensitiveDefault { get; } =
		LanguageServerFeatureProviderOptions.Default with
		{
			IdentityPolicy = new DocumentIdentityPolicy
			{
				DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive,
				VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [s_insensitiveVolume] = LocalPathComparisonPolicy.CaseInsensitive },
			},
		};

	[TestMethod]
	public async Task RenameDocument_CaseOnlyOnACaseSensitiveVolume_ClosesTheOldSpellingAndOpensTheNewOne()
	{
		string oldPath = Path.Combine(s_sensitiveVolume, "Script.test");
		string newPath = Path.Combine(s_sensitiveVolume, "script.test");

		using var client = new FakeLanguageServerClient { IsReady = false };
		using var host = new LanguageServerFeatureProviderTestHost([s_workspaceRoot], client, SensitiveVolumeBelowInsensitiveDefault);

		host.Provider.OpenDocument(TestDocumentUris.Of(oldPath), Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, s_waitTimeout).ConfigureAwait(false));

		host.Provider.RenameDocument(TestDocumentUris.Of(oldPath), TestDocumentUris.Of(newPath), Content);

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, s_waitTimeout).ConfigureAwait(false));
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 2, s_waitTimeout).ConfigureAwait(false));
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => host.RenamedPaths.Contains(newPath), s_waitTimeout).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task RenameDocument_CaseOnlyOnACaseInsensitiveVolume_SendsNothing()
	{
		string oldPath = Path.Combine(s_insensitiveVolume, "Script.test");
		string newPath = Path.Combine(s_insensitiveVolume, "script.test");

		using var client = new FakeLanguageServerClient { IsReady = false };
		using var host = new LanguageServerFeatureProviderTestHost([s_workspaceRoot], client, InsensitiveVolumeBelowSensitiveDefault);

		host.Provider.OpenDocument(TestDocumentUris.Of(oldPath), Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, s_waitTimeout).ConfigureAwait(false));

		host.Provider.RenameDocument(TestDocumentUris.Of(oldPath), TestDocumentUris.Of(newPath), Content);

		await host.Provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.AreEqual(1, client.GetSentMethodCount("textDocument/didOpen"));
		Assert.AreEqual(0, client.GetSentMethodCount("textDocument/didClose"));
		Assert.IsEmpty(host.RenamedPaths);
	}

	[TestMethod]
	public async Task RenameDocument_CaseOnlyInOneProviderWithBothKindsOfVolume_FollowsTheVolumeOfEachFile()
	{
		string insensitiveOld = Path.Combine(s_workspaceRoot, "other", "Script.test");
		string insensitiveNew = Path.Combine(s_workspaceRoot, "other", "script.test");
		string sensitiveOld = Path.Combine(s_sensitiveVolume, "Script.test");
		string sensitiveNew = Path.Combine(s_sensitiveVolume, "script.test");

		using var client = new FakeLanguageServerClient { IsReady = false };
		using var host = new LanguageServerFeatureProviderTestHost([s_workspaceRoot], client, SensitiveVolumeBelowInsensitiveDefault);

		host.Provider.OpenDocument(TestDocumentUris.Of(insensitiveOld), Content);
		host.Provider.OpenDocument(TestDocumentUris.Of(sensitiveOld), Content);

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 2, s_waitTimeout).ConfigureAwait(false));

		// The spelling in the case-insensitive region is the same document, so it changes nothing.
		host.Provider.RenameDocument(TestDocumentUris.Of(insensitiveOld), TestDocumentUris.Of(insensitiveNew), Content);

		await host.Provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.AreEqual(2, client.GetSentMethodCount("textDocument/didOpen"));
		Assert.AreEqual(0, client.GetSentMethodCount("textDocument/didClose"));

		host.Provider.RenameDocument(TestDocumentUris.Of(sensitiveOld), TestDocumentUris.Of(sensitiveNew), Content);

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, s_waitTimeout).ConfigureAwait(false));
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 3, s_waitTimeout).ConfigureAwait(false));
		Assert.AreEqual(sensitiveNew, Assert.ContainsSingle(host.RenamedPaths));
	}
}
