using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the folding-range request through the framework pipeline.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderFoldingRangeTests
{
	[TestMethod]
	public async Task GetFoldingRangesAsync_SendsTheFoldingRangeRequestAndMapsTheResponse()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "function spawn(room)\n  local a = 1\nend\n";

		using var client = new FakeStatefulLanguageServerClient
		{
			FoldingRangeResponse = JsonSerializer.SerializeToElement(
				new object[]
				{
					new
					{
						startLine = 0,
						startCharacter = 20,
						endLine = 2,
						kind = "region",
					},
				}
			),
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		IReadOnlyList<FoldingRange>? ranges = await provider.GetFoldingRangesAsync(
			new FoldingRangeRequest(TestDocumentUris.Of(filePath), content),
			TestContext.CancellationToken
		);

		JsonElement parameters = client.GetLastRequestParameters("textDocument/foldingRange");

		Assert.AreEqual(FileUriConversion.FromPath(filePath), parameters.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.IsNotNull(ranges);
		Assert.AreEqual(new FoldingRange(0, 2) { Kind = FoldingRangeKind.Region }, Assert.ContainsSingle(ranges));
	}

	[TestMethod]
	public async Task GetFoldingRangesAsync_WhenUnsupported_ReturnsNullAndSendsNoRequest()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient { SupportsFoldingRanges = false };
		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		IReadOnlyList<FoldingRange>? ranges = await provider.GetFoldingRangesAsync(
			new FoldingRangeRequest(TestDocumentUris.Of(filePath), "local value = 1"),
			TestContext.CancellationToken
		);

		// The member is capability-gated: without a negotiated folding provider the request is skipped before the document is synchronized,
		// so no traffic is produced at all.
		Assert.IsNull(ranges);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetFoldingRangesAsync_ADocumentThatIsNoFile_ReturnsNullWithoutSending()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		IReadOnlyList<FoldingRange>? ranges = await provider.GetFoldingRangesAsync(
			new FoldingRangeRequest(TestDocumentUris.NonFile, "local value = 1"),
			TestContext.CancellationToken
		);

		Assert.IsNull(ranges);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetFoldingRangesAsync_NullRequest_Throws()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => provider.GetFoldingRangesAsync(null!, TestContext.CancellationToken));
	}

	public required TestContext TestContext { get; set; }
}
