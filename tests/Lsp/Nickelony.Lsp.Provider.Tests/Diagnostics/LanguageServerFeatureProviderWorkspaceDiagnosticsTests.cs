using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the diagnostics a server publishes for documents that the host has not opened.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderWorkspaceDiagnosticsTests
{
	private static readonly LanguageServerFeatureProviderOptions s_reporting = new() { ReportWorkspaceDiagnostics = true };

	private static PublishDiagnosticsParams Publish(string uri, params (int Line, int Character, string Message)[] diagnostics)
	{
		return new PublishDiagnosticsParams(
			uri,
			Version: null,

			[
				.. diagnostics.Select(diagnostic => new DiagnosticPayload(
					Range: new RangePayload(
						new PositionPayload(diagnostic.Line, diagnostic.Character),
						new PositionPayload(diagnostic.Line, diagnostic.Character + 3)
					),

					Severity: Protocol.DiagnosticSeverity.Warning,
					Message: diagnostic.Message,
					Source: "test",
					Code: null
				)),
			]
		);
	}

	private static string UnopenedUri => new Uri(TestPaths.Script("other.test")).AbsoluteUri;

	[TestMethod]
	public void ByDefault_AnUnopenedDocumentReportsNothing()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		var updates = new List<WorkspaceDiagnosticsUpdatedEventArgs>();
		provider.WorkspaceDiagnosticsUpdated += (_, eventArgs) => updates.Add(eventArgs);

		client.PublishDiagnostics(Publish(UnopenedUri, (1, 2, "Unused local.")));

		Assert.IsEmpty(updates);
		Assert.IsEmpty(provider.GetWorkspaceDiagnostics());
	}

	[TestMethod]
	public void WithTheOption_AnUnopenedDocumentReportsItsDiagnosticsKeyedByUri()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		// A host reads the source with a type test, so the provider must answer as the interface.
		var source = provider as IWorkspaceDiagnosticsSource;
		Assert.IsNotNull(source);

		var updates = new List<WorkspaceDiagnosticsUpdatedEventArgs>();
		source.WorkspaceDiagnosticsUpdated += (_, eventArgs) => updates.Add(eventArgs);

		client.PublishDiagnostics(Publish(UnopenedUri, (4, 2, "Second."), (1, 0, "First.")));

		WorkspaceDiagnosticsUpdatedEventArgs update = Assert.ContainsSingle(updates);

		Assert.AreEqual(TestDocumentUris.Of(TestPaths.Script("other.test")).ToString(), update.DocumentUri.ToString());
		Assert.AreSequenceEqual(["First.", "Second."], update.Diagnostics.Select(diagnostic => diagnostic.Message));
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 3)), update.Diagnostics[0].Range);
		Assert.AreEqual("test", update.Diagnostics[0].Source);

		KeyValuePair<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> listed = Assert.ContainsSingle(source.GetWorkspaceDiagnostics());

		Assert.AreEqual(update.DocumentUri.ToString(), listed.Key.ToString());
		Assert.AreSequenceEqual(update.Diagnostics, listed.Value);
	}

	[TestMethod]
	public void WithTheOption_APublicationEqualToTheStoredSetRaisesNothingAndAnEmptyOneClearsTheDocument()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		var updates = new List<WorkspaceDiagnosticsUpdatedEventArgs>();
		provider.WorkspaceDiagnosticsUpdated += (_, eventArgs) => updates.Add(eventArgs);

		client.PublishDiagnostics(Publish(UnopenedUri, (1, 2, "Unused local.")));
		client.PublishDiagnostics(Publish(UnopenedUri, (1, 2, "Unused local.")));

		Assert.HasCount(1, updates);

		client.PublishDiagnostics(Publish(UnopenedUri));

		Assert.HasCount(2, updates);
		Assert.IsEmpty(updates[1].Diagnostics);
		Assert.IsEmpty(provider.GetWorkspaceDiagnostics());

		// Clearing a document that holds nothing is not a change.
		client.PublishDiagnostics(Publish(UnopenedUri));

		Assert.HasCount(2, updates);
	}

	[TestMethod]
	public async Task WithTheOption_ADocumentTheHostOpensLeavesTheWorkspaceSetAndKeepsItsOwnDiagnostics()
	{
		string filePath = TestPaths.Script("other.test");

		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		var updates = new List<WorkspaceDiagnosticsUpdatedEventArgs>();
		provider.WorkspaceDiagnosticsUpdated += (_, eventArgs) => updates.Add(eventArgs);

		client.PublishDiagnostics(Publish(UnopenedUri, (1, 2, "Unused local.")));

		provider.OpenDocument(TestDocumentUris.Of(filePath), "local a = 1\nlocal unused = 2\n");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 0, TestPolling.DefaultTimeout));
		Assert.IsEmpty(updates[^1].Diagnostics);

		int updatesWhileOpen = updates.Count;

		client.PublishDiagnostics(Publish(UnopenedUri, (1, 6, "Unused local `unused`.")));

		Assert.HasCount(updatesWhileOpen, updates);
		Assert.HasCount(1, provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics);
	}

	[TestMethod]
	public async Task WithTheOption_TheEmptySetOfADocumentTheHostOpensNamesTheUriTheServerSent()
	{
		string serverSpelling = new Uri(TestPaths.Script("Other.test")).AbsoluteUri;

		using var client = new FakeStatefulLanguageServerClient();

		// Below a case-insensitive identity the host's spelling of the file and the server's name one document.
		using LanguageServerFeatureProvider provider = TestProviders.Create(
			[TestPaths.Root],
			client,

			s_reporting with
			{
				DocumentIdentity = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseInsensitive },
			}
		);

		var updates = new List<WorkspaceDiagnosticsUpdatedEventArgs>();
		provider.WorkspaceDiagnosticsUpdated += (_, eventArgs) => updates.Add(eventArgs);

		client.PublishDiagnostics(Publish(serverSpelling, (1, 2, "Unused local.")));

		string listedKey = Assert.ContainsSingle(provider.GetWorkspaceDiagnostics()).Key.ToString();

		provider.OpenDocument(TestDocumentUris.Of(TestPaths.Script("other.test")), "local a = 1\n");

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 0, TestPolling.DefaultTimeout));

		Assert.IsEmpty(updates[^1].Diagnostics);
		Assert.AreEqual(listedKey, updates[^1].DocumentUri.ToString());
		Assert.AreEqual(updates[0].DocumentUri.ToString(), updates[^1].DocumentUri.ToString());
	}

	[TestMethod]
	public void WithTheOption_AProfileWithoutAMappingPolicyReportsNothing()
	{
		using var client = new FakeStatefulLanguageServerClient();

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootDirectoryPaths: [TestPaths.Root],
			client,
			options: s_reporting,

			profile: TestProviders.CreateProfile() with
			{
				DiagnosticMappingPolicy = null,
			}
		);

		client.PublishDiagnostics(Publish(UnopenedUri, (1, 2, "Unused local.")));

		Assert.IsEmpty(provider.GetWorkspaceDiagnostics());
	}

	[TestMethod]
	public void WithTheOption_ADocumentOfAnUnservedSchemeReportsNothing()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		client.PublishDiagnostics(Publish("untitled:Untitled-1", (1, 2, "Unused local.")));

		Assert.IsEmpty(provider.GetWorkspaceDiagnostics());
	}

	[TestMethod]
	[DataRow(FileUriAuthorityPolicy.LocalOnly, 0)]
	[DataRow(FileUriAuthorityPolicy.AllowRemote, 1)]
	public void WithTheOption_AFileOnAnotherMachineFollowsTheFileUriAuthorityPolicy(FileUriAuthorityPolicy authority, int reported)
	{
		using var client = new FakeStatefulLanguageServerClient();

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			[TestPaths.Root],
			client,

			s_reporting with
			{
				FileUriAuthority = authority,
			}
		);

		client.PublishDiagnostics(Publish("file://server/share/other.test", (1, 2, "Unused local.")));

		Assert.HasCount(reported, provider.GetWorkspaceDiagnostics());
	}

	[TestMethod]
	public void AfterDisposal_TheSetIsEmptyAndNoUpdateIsRaised()
	{
		using var client = new FakeStatefulLanguageServerClient();
		LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		client.PublishDiagnostics(Publish(UnopenedUri, (1, 2, "Unused local.")));
		provider.Dispose();

		Assert.IsEmpty(provider.GetWorkspaceDiagnostics());
	}
}
