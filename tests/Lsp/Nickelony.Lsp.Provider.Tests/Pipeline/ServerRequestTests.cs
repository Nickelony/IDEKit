using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class ServerRequestTests
{
	[TestMethod]
	public async Task Create_SendsTheParametersThroughTheTypedRequestMethodOfTheClient()
	{
		using var client = new FakeLanguageServerClient { SendRequestHandler = (_, _, _) => Task.FromResult<object?>(null) };

		var parameters = new TextDocumentPositionParams(new TextDocumentIdentifier("file:///a.test"), new PositionPayload(1, 2));

		ServerRequest<HoverResponse?> request = ServerRequest.Create(
			LspMethodNames.Hover,
			parameters,
			LanguageServerClientExtensions.RequestHoverAsync
		);

		HoverResponse? response = await request.Send(client, TestContext.CancellationToken);

		Assert.IsNull(response);
		Assert.AreEqual(LspMethodNames.Hover, request.Label);
		Assert.AreEqual(1, client.GetSentMethodCount(LspMethodNames.Hover));
	}

	public required TestContext TestContext { get; set; }
}
