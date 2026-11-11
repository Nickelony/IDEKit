using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class DocumentRequestDescriptorTests
{
	[TestMethod]
	public void Constructor_WithoutAnOffsetOrCapabilityGate_DescribesADocumentScopedRequestThatIsAlwaysAttempted()
	{
		var descriptor = new DocumentRequestDescriptor<string, int>(
			buildRequest: static (_, _, _) => TestRequests.Untyped<string>("textDocument/example", new object()),
			parseResponse: static (response, _) => response.Length,
			fallbackValue: -1
		);

		Assert.AreEqual(-1, descriptor.FallbackValue);
		Assert.IsNull(descriptor.Offset);
		Assert.IsNull(descriptor.SupportsRequest);
	}

	[TestMethod]
	public void Constructor_KeepsTheDelegatesAndTheCaretOffsetItWasGiven()
	{
		var buildRequest = new Func<TextDocumentIdentifier, PositionPayload, RequestedDocument, ServerRequest<string>>(
			static (document, position, _) => TestRequests.Untyped<string>("textDocument/example", (document, position))
		);

		var parseResponse = new Func<string, RequestedDocument, int>(static (response, _) => response.Length);
		var supportsRequest = new Func<ILanguageServerClient, bool>(static client => client.NegotiatedCapabilities.SupportsHover);

		var descriptor = new DocumentRequestDescriptor<string, int>(
			buildRequest,
			parseResponse,
			fallbackValue: -1,
			supportsRequest,
			offset: 37
		);

		Assert.AreSame(buildRequest, descriptor.BuildRequest);
		Assert.AreSame(parseResponse, descriptor.ParseResponse);
		Assert.AreSame(supportsRequest, descriptor.SupportsRequest);
		Assert.AreEqual(37, descriptor.Offset);
	}
}
