using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class DocumentRequestDescriptorTests
{
	[TestMethod]
	public void Constructor_WithoutAnOffsetOrCapabilityGate_DescribesADocumentScopedRequestThatIsAlwaysAttempted()
	{
		var descriptor = new DocumentRequestDescriptor<string, int>(
			method: "textDocument/example",
			buildParameters: static (_, _, _) => new object(),
			parseResponse: static (response, _) => response.Length,
			fallbackValue: -1
		);

		Assert.AreEqual("textDocument/example", descriptor.Method);
		Assert.AreEqual(-1, descriptor.FallbackValue);
		Assert.IsNull(descriptor.Offset);
		Assert.IsNull(descriptor.SupportsRequest);
	}

	[TestMethod]
	public void Constructor_KeepsTheDelegatesAndTheCaretOffsetItWasGiven()
	{
		var buildParameters = new Func<TextDocumentIdentifier, PositionPayload, RequestedDocument, object>(
			static (document, position, _) => (document, position)
		);

		var parseResponse = new Func<string, RequestedDocument, int>(static (response, _) => response.Length);
		var supportsRequest = new Func<ILanguageServerClient, bool>(static client => client.NegotiatedCapabilities.SupportsHover);

		var descriptor = new DocumentRequestDescriptor<string, int>(
			method: "textDocument/example",
			buildParameters,
			parseResponse,
			fallbackValue: -1,
			supportsRequest,
			offset: 37
		);

		Assert.AreSame(buildParameters, descriptor.BuildParameters);
		Assert.AreSame(parseResponse, descriptor.ParseResponse);
		Assert.AreSame(supportsRequest, descriptor.SupportsRequest);
		Assert.AreEqual(37, descriptor.Offset);
	}
}
