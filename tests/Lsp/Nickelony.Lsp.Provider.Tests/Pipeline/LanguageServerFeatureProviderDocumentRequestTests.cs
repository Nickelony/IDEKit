using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers how a language package sends a server-specific document request through the provider.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderDocumentRequestTests
{
	private const string Method = "vendor/describeDocument";

	// The route a language package would declare for a vendor extension of its server: the server answers the number of lines and the text of the
	// line at the requested position.
	private static DocumentRequest<(int Lines, string Line)?> DescribeRequest(DocumentUri documentUri, string text, int? offset = null)
	{
		return new DocumentRequest<(int Lines, string Line)?>(
			documentUri,
			documentText: text,
			Method,

			buildParameters: (document, position) =>
				new
				{
					textDocument = new { uri = document.DocumentUri.ToString() },
					position = new { line = position.Line, character = position.Character },
				},

			parseResponse: (response, document) =>
			{
				int line = response.GetProperty("line").GetInt32();
				return (response.GetProperty("lines").GetInt32(), document.LineMap.GetLineText(line));
			},

			fallbackValue: null
		)
		{
			Offset = offset,
		};
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_ThroughTheTargetInterface_SendsTheSameRequest()
	{
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient();
		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { lines = 2, line = 0 }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		// A language package holds the interface, so a test hands it a fake and the provider serves it unchanged.
		IDocumentRequestTarget target = provider;

		(int Lines, string Line)? answer = await target.SendDocumentRequestAsync(
			DescribeRequest(TestDocumentUris.Of(filePath), "first\nsecond", offset: 1),
			TestContext.CancellationToken
		);

		Assert.AreEqual((2, "first"), answer);
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_SynchronizesTheDocumentSendsTheRequestAndParsesTheAnswer()
	{
		string filePath = TestPaths.Script("test.test");
		const string text = "first\nsecond\nthird";

		using var client = new FakeStatefulLanguageServerClient();
		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { lines = 3, line = 1 }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		(int Lines, string Line)? answer = await provider.SendDocumentRequestAsync(
			DescribeRequest(TestDocumentUris.Of(filePath), text, offset: 8),
			TestContext.CancellationToken
		);

		Assert.AreEqual((3, "second"), answer);
		Assert.AreSequenceEqual(["textDocument/didOpen", Method], client.GetSentMethodNames());

		JsonElement parameters = client.GetLastRequestParameters(Method);

		Assert.AreEqual(FileUriConversion.FromPath(filePath), parameters.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.AreEqual(1, parameters.GetProperty("position").GetProperty("line").GetInt32());
		Assert.AreEqual(2, parameters.GetProperty("position").GetProperty("character").GetInt32());
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_ForAWholeDocumentRequest_PassesTheFirstPosition()
	{
		using var client = new FakeStatefulLanguageServerClient();
		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { lines = 1, line = 0 }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await provider.SendDocumentRequestAsync(
			DescribeRequest(TestDocumentUris.Of(TestPaths.Script("test.test")), "text"),
			TestContext.CancellationToken
		);

		JsonElement position = client.GetLastRequestParameters(Method).GetProperty("position");

		Assert.AreEqual(0, position.GetProperty("line").GetInt32());
		Assert.AreEqual(0, position.GetProperty("character").GetInt32());
	}

	[TestMethod]
	[DataRow(99, 1, 6, DisplayName = "An offset past the text clamps to its end")]
	[DataRow(-5, 0, 0, DisplayName = "A negative offset clamps to the start")]
	public async Task SendDocumentRequestAsync_ForAnOffsetOutsideTheText_ClampsItInsteadOfThrowing(int offset, int expectedLine, int expectedCharacter)
	{
		using var client = new FakeStatefulLanguageServerClient();
		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { lines = 2, line = 0 }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await provider.SendDocumentRequestAsync(
			DescribeRequest(TestDocumentUris.Of(TestPaths.Script("test.test")), "first\nsecond", offset),
			TestContext.CancellationToken
		);

		JsonElement position = client.GetLastRequestParameters(Method).GetProperty("position");

		Assert.AreEqual(expectedLine, position.GetProperty("line").GetInt32());
		Assert.AreEqual(expectedCharacter, position.GetProperty("character").GetInt32());
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_SendsTheTextOfTheRequestToTheServerBeforeTheRequestAfterTheHostOpenedTheDocument()
	{
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient();
		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { lines = 1, line = 0 }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		provider.OpenDocument(TestDocumentUris.Of(filePath), "old");

		await provider.SendDocumentRequestAsync(DescribeRequest(TestDocumentUris.Of(filePath), "newer"), TestContext.CancellationToken);

		Assert.AreSequenceEqual(["textDocument/didOpen", "textDocument/didChange", Method], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_WhenTheCapabilityGateDeclines_ReturnsTheFallbackAndSendsNothing()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		DocumentRequest<(int Lines, string Line)?> request = DescribeRequest(TestDocumentUris.Of(TestPaths.Script("test.test")), "text") with
		{
			SupportsRequest = static capabilities => capabilities.ExecuteCommandNames.Contains(Method),
		};

		Assert.IsNull(await provider.SendDocumentRequestAsync(request, TestContext.CancellationToken));
		Assert.IsEmpty(client.GetSentMethodNames());

		client.ExecuteCommandNames = [Method];
		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { lines = 1, line = 0 }));

		Assert.IsNotNull(await provider.SendDocumentRequestAsync(request, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_WhenTheServerAnswersJsonNull_ReturnsTheFallbackWithoutParsing()
	{
		using var client = new FakeStatefulLanguageServerClient();
		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(JsonSerializer.SerializeToElement<object?>(null));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		int parses = 0;

		var request = new DocumentRequest<string>(
			documentUri: TestDocumentUris.Of(TestPaths.Script("test.test")),
			documentText: "text",
			Method,
			buildParameters: static (_, _) => new { },

			parseResponse: (_, _) =>
			{
				parses++;
				return "parsed";
			},

			fallbackValue: "fallback"
		);

		Assert.AreEqual("fallback", await provider.SendDocumentRequestAsync(request, TestContext.CancellationToken));
		Assert.AreEqual(0, parses);
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_WhenTheServerRejectsTheRequest_ReturnsTheFallback()
	{
		using var client = new FakeStatefulLanguageServerClient();

		client.CustomRequestHandlers[Method] = (_, _) =>
			throw new LanguageServerResponseErrorException(-32601, "Method not found.", innerException: null);

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		(int Lines, string Line)? answer = await provider.SendDocumentRequestAsync(
			DescribeRequest(TestDocumentUris.Of(TestPaths.Script("test.test")), "text"),
			TestContext.CancellationToken
		);

		Assert.IsNull(answer);
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_WhenADelegateThrows_PropagatesItsException()
	{
		using var client = new FakeStatefulLanguageServerClient();
		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { lines = 1, line = 0 }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		var request = new DocumentRequest<string>(
			documentUri: TestDocumentUris.Of(TestPaths.Script("test.test")),
			documentText: "text",
			Method,
			buildParameters: static (_, _) => new { },
			parseResponse: static (_, _) => throw new InvalidOperationException("parse failed"),
			fallbackValue: "fallback"
		);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => provider.SendDocumentRequestAsync(request, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_WhenTheServerAnswersNothingInTime_TimesOutAsARepeatableReadAndCountsTowardTheRestart()
	{
		using var client = new FakeStatefulLanguageServerClient();

		// The server holds the answer until the request timeout ends the wait, which only a repeatable read has.
		client.CustomRequestHandlers[Method] = async (_, cancellationToken) =>
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
			return default;
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			[TestPaths.Root],
			client,
			options: new LanguageServerFeatureProviderOptions { RequestTimeout = TimeSpan.FromMilliseconds(100), RequestTimeoutRestartThreshold = 1 }
		);

		(int Lines, string Line)? answer = await provider.SendDocumentRequestAsync(
			DescribeRequest(TestDocumentUris.Of(TestPaths.Script("test.test")), "text"),
			TestContext.CancellationToken
		);

		Assert.IsNull(answer);
		Assert.AreEqual(1, client.MarkConnectionUnhealthyCallCount);
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_AtAConnectionBoundary_SendsTheRequestOnceMore()
	{
		using var client = new FakeStatefulLanguageServerClient { ConnectionChangedRequestFailuresRemaining = 1 };
		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { lines = 1, line = 0 }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		(int Lines, string Line)? answer = await provider.SendDocumentRequestAsync(
			DescribeRequest(TestDocumentUris.Of(TestPaths.Script("test.test")), "text"),
			TestContext.CancellationToken
		);

		Assert.AreEqual((1, "text"), answer);
		Assert.AreEqual(2, client.GetSentMethodCount(Method));
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_ForADocumentThatIsNoFile_ReturnsTheFallbackWithoutSending()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		Assert.IsNull(await provider.SendDocumentRequestAsync(DescribeRequest(TestDocumentUris.NonFile, "text"), TestContext.CancellationToken));
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_WithACanceledToken_ThrowsWithoutSending()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			provider.SendDocumentRequestAsync(DescribeRequest(TestDocumentUris.Of(TestPaths.Script("test.test")), "text"), canceled.Token)
		);

		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task SendDocumentRequestAsync_RejectsANullRequest()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => provider.SendDocumentRequestAsync<string>(null!, TestContext.CancellationToken));
	}

	public required TestContext TestContext { get; set; }
}
