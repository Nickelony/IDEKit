using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers a rename onto a document the provider already tracks: the server never keeps a copy of a document that no host
/// holds, and the leases of the renamed document follow it.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderRenameOntoTrackedTests
{
	private const string DidOpenMethod = "textDocument/didOpen";
	private const string DidChangeMethod = "textDocument/didChange";
	private const string DidCloseMethod = "textDocument/didClose";

	private static readonly string s_workspaceRoot = TestPaths.Root;
	private static readonly string s_sourcePath = TestPaths.Script("a.test");
	private static readonly string s_destinationPath = TestPaths.Script("b.test");

	[TestMethod]
	public async Task RenameDocument_OntoADestinationNoHostHolds_ClosesTheDestinationAndTheSourceAndOpensTheRenamedDocument()
	{
		using var client = new FakeStatefulLanguageServerClient
		{
			HoverResponse = JsonSerializer.SerializeToElement(new { contents = new { kind = "markdown", value = "Hover docs." } }),
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		// A request leaves the destination tracked and open on the server without any host holding it.
		HoverInformation? hover = await provider.GetHoverAsync(
			filePath: s_destinationPath,
			documentText: "destination",
			position: new TextPosition(0, 0),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsNotNull(hover);

		provider.OpenDocument(TestDocumentUris.Of(s_sourcePath), "source");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 2, TestPolling.DefaultTimeout));

		provider.RenameDocument(TestDocumentUris.Of(s_sourcePath), TestDocumentUris.Of(s_destinationPath), "source");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 3, TestPolling.DefaultTimeout));

		provider.CloseDocument(TestDocumentUris.Of(s_destinationPath));
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidCloseMethod, 3, TestPolling.DefaultTimeout));

		string[] expectedWire =
		[
			"didOpen b.test",
			"didOpen a.test",
			"didClose b.test",
			"didClose a.test",
			"didOpen b.test",
			"didClose b.test",
		];

		Assert.AreSequenceEqual(expectedWire, DescribeWire(client));
	}

	[TestMethod]
	public async Task RenameDocument_OntoADestinationAHostHolds_MovesTheLeasesAndClosesTheSource()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_sourcePath), "source");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		provider.OpenDocument(TestDocumentUris.Of(s_destinationPath), "destination");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 2, TestPolling.DefaultTimeout));

		provider.RenameDocument(TestDocumentUris.Of(s_sourcePath), TestDocumentUris.Of(s_destinationPath), "source");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 3, TestPolling.DefaultTimeout));

		// The renamed document holds the open lease of the source beside the one of the destination, so one close leaves it open.
		provider.CloseDocument(TestDocumentUris.Of(s_destinationPath));
		await provider.WaitForBackgroundTasksAsync();

		Assert.AreEqual(0, client.GetSentMethodCount(DidChangeMethod));
		Assert.AreEqual(2, client.GetSentMethodCount(DidCloseMethod));

		provider.CloseDocument(TestDocumentUris.Of(s_destinationPath));
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidCloseMethod, 3, TestPolling.DefaultTimeout));

		string[] expectedWire =
		[
			"didOpen a.test",
			"didOpen b.test",
			"didClose b.test",
			"didClose a.test",
			"didOpen b.test",
			"didClose b.test",
		];

		Assert.AreSequenceEqual(expectedWire, DescribeWire(client));

		JsonElement reopen = client.GetNotificationParameters(DidOpenMethod)[2].GetProperty("textDocument");

		Assert.AreEqual("source", reopen.GetProperty("text").GetString());
	}

	[TestMethod]
	public async Task RenameDocument_OntoADestinationAHostHoldsWithTheSameText_ClosesOnlyTheSource()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_sourcePath), "same");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		provider.OpenDocument(TestDocumentUris.Of(s_destinationPath), "same");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 2, TestPolling.DefaultTimeout));

		provider.RenameDocument(TestDocumentUris.Of(s_sourcePath), TestDocumentUris.Of(s_destinationPath), "same");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidCloseMethod, 1, TestPolling.DefaultTimeout));

		await provider.WaitForBackgroundTasksAsync();

		Assert.AreSequenceEqual(["didOpen a.test", "didOpen b.test", "didClose a.test"], DescribeWire(client));
	}

	// Names each notification by its method and the file of its document, in the order the client received them.
	private static string[] DescribeWire(FakeStatefulLanguageServerClient client)
	{
		var nextIndexOfMethod = new Dictionary<string, int>(StringComparer.Ordinal);
		var lines = new List<string>();

		foreach (string method in client.GetSentMethodNames().Where(static method => method is DidOpenMethod or DidChangeMethod or DidCloseMethod))
		{
			int index = nextIndexOfMethod.GetValueOrDefault(method);

			nextIndexOfMethod[method] = index + 1;

			string uri = client.GetNotificationParameters(method)[index].GetProperty("textDocument").GetProperty("uri").GetString()!;

			lines.Add($"{method["textDocument/".Length..]} {uri[(uri.LastIndexOf('/') + 1)..]}");
		}

		return [.. lines];
	}

	public required TestContext TestContext { get; set; }
}
