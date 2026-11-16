using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the URI a document request names when the host spells the document differently than it did at the open.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderRequestUriTests
{
	private const string Content = "local value = 1";

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task GetHoverAsync_ForADocumentOpenedUnderAnotherSpelling_NamesTheUriTheServerOpened()
	{
		DocumentUri openedUri = TestDocumentUris.Of(TestPaths.Script("Mixed.test"));
		DocumentUri requestedUri = TestDocumentUris.Of(TestPaths.Script("mixed.test"));

		var hoverUris = new List<string>();

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			SupportsHover = true,

			SendRequestHandler = (method, parameters, _) =>
			{
				if (method == LspMethodNames.Hover)
					hoverUris.Add(((TextDocumentPositionParams)parameters).TextDocument.Uri);

				return Task.FromResult<object?>(null);
			},
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, TestOptions.CaseInsensitive);

		provider.OpenDocument(openedUri, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync(LspMethodNames.DidOpen, 1, TestPolling.DefaultTimeout));

		await provider.GetHoverAsync(new HoverRequest(requestedUri, Content, hoveredOffset: 0), TestContext.CancellationToken);

		Assert.AreSequenceEqual([openedUri.ToString()], hoverUris);
		Assert.AreEqual(1, client.GetSentMethodCount(LspMethodNames.DidOpen));
	}

	public required TestContext TestContext { get; set; }
}
