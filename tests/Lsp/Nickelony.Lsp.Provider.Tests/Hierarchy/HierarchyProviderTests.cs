using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class HierarchyProviderTests
{
	private const long Generation = 5;

	// The function name `a` stands at character 15 of the first line.
	private const string Document = "local function a() end\nprint(a)";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.lua"));

	private static string Uri(string name) => TestDocumentUris.Of(TestPaths.Script(name)).ToString();

	private static object RangeOf(int line, int start, int end) =>
		new { start = new { line, character = start }, end = new { line, character = end } };

	private static object ItemShape(string name, string uri, int line = 0, object? data = null)
	{
		return new
		{
			name,
			kind = 12,
			tags = new[] { 1 },
			detail = "a.lua",
			uri,
			range = RangeOf(line, 0, 22),
			selectionRange = RangeOf(line, 15, 16),
			data = data ?? new { id = 17 },
		};
	}

	private static HierarchyItemPayload Payload(object shape) => TestPayloads.Deserialize<HierarchyItemPayload>(shape);

	private static (SynchronizerTestHost Host, RecordingDocumentRequestPipeline Pipeline, HierarchyProvider Provider) Create(
		Action<FakeLanguageServerClient>? configure = null
	)
	{
		var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			SupportsCallHierarchy = true,
			SupportsTypeHierarchy = true,
		};

		configure?.Invoke(client);

		var host = new SynchronizerTestHost(client, providerOptions: null);
		var pipeline = new RecordingDocumentRequestPipeline();

		return (host, pipeline, new HierarchyProvider(pipeline, host.Context, host.Runner));
	}

	private static async Task<HierarchyItem> PreparedAsync(
		RecordingDocumentRequestPipeline pipeline,
		HierarchyProvider provider,
		CancellationToken cancellationToken
	)
	{
		pipeline.Response = (IReadOnlyList<HierarchyItemPayload>)[Payload(ItemShape("a", s_documentUri.ToString()))];

		return Assert.ContainsSingle(
			await provider.PrepareCallHierarchyAsync(new HierarchyRequest(s_documentUri, Document, 15), cancellationToken).ConfigureAwait(false)
		);
	}

	[TestMethod]
	public async Task PrepareCallHierarchyAsync_SendsThePositionGatedOnTheFlag()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create();

		using (host)
		{
			await provider
				.PrepareCallHierarchyAsync(new HierarchyRequest(s_documentUri, Document, 15), TestContext.CancellationToken)
				.ConfigureAwait(false);

			RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

			Assert.AreEqual(LspMethodNames.PrepareCallHierarchy, request.Method);
			Assert.AreEqual(15, request.Offset);

			using var supported = new FakeLanguageServerClient { SupportsCallHierarchy = true };
			using var typesOnly = new FakeLanguageServerClient { SupportsTypeHierarchy = true };

			Assert.IsTrue(request.SupportsRequest!(supported));
			Assert.IsFalse(request.SupportsRequest!(typesOnly));
		}
	}

	[TestMethod]
	public async Task PrepareTypeHierarchyAsync_SendsThePositionGatedOnItsOwnFlag()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create();

		using (host)
		{
			await provider
				.PrepareTypeHierarchyAsync(new HierarchyRequest(s_documentUri, Document, 15), TestContext.CancellationToken)
				.ConfigureAwait(false);

			RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

			Assert.AreEqual(LspMethodNames.PrepareTypeHierarchy, request.Method);

			using var callsOnly = new FakeLanguageServerClient { SupportsCallHierarchy = true };

			Assert.IsFalse(request.SupportsRequest!(callsOnly));
		}
	}

	[TestMethod]
	public async Task PrepareCallHierarchyAsync_ReadsTheItemAndNamesTheRequestedDocumentAsTheRequestDid()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create();

		using (host)
		{
			// LuaLS writes the drive letter in another case than the host does, so the text of the URI differs from the request's.
			string uri = s_documentUri.ToString();

			string otherCase = string.Concat(
				uri.AsSpan(0, 8),
				(char.IsUpper(uri[8]) ? char.ToLowerInvariant(uri[8]) : char.ToUpperInvariant(uri[8])).ToString(),
				uri.AsSpan(9)
			);

			pipeline.Response =
				(IReadOnlyList<HierarchyItemPayload>)[Payload(ItemShape("a", otherCase)), Payload(ItemShape("other", Uri("b.lua"), line: 3))];

			IReadOnlyList<HierarchyItem> items = await provider
				.PrepareCallHierarchyAsync(new HierarchyRequest(s_documentUri, Document, 15), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.HasCount(2, items);

			Assert.AreEqual("a", items[0].Name);
			Assert.AreEqual(DocumentSymbolKind.Function, items[0].Kind);
			Assert.AreEqual("a.lua", items[0].Detail);
			Assert.IsTrue(items[0].IsDeprecated);
			Assert.AreSame(s_documentUri, items[0].DocumentUri);
			Assert.AreEqual(new TextPositionRange(new TextPosition(0, 15), new TextPosition(0, 16)), items[0].SelectionRange);

			var offer = (HierarchyOffer)items[0].Data!;

			Assert.AreSame(provider, offer.Owner);
			Assert.AreEqual(Generation, offer.ConnectionGeneration);
			Assert.AreEqual(17, offer.Payload.Data?.GetProperty("id").GetInt32());

			Assert.AreNotSame(s_documentUri, items[1].DocumentUri);
		}
	}

	[TestMethod]
	public async Task PrepareCallHierarchyAsync_LeavesOutAnItemWithoutANameAUriOrRanges()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create();

		using (host)
		{
			pipeline.Response =
				(IReadOnlyList<HierarchyItemPayload>)
					[
						Payload(
							new
							{
								kind = 12,
								uri = s_documentUri.ToString(),
								range = RangeOf(0, 0, 1),
								selectionRange = RangeOf(0, 0, 1),
							}
						),

						Payload(
							new
							{
								name = "no uri",
								kind = 12,
								range = RangeOf(0, 0, 1),
								selectionRange = RangeOf(0, 0, 1),
							}
						),

						Payload(
							new
							{
								name = "no range",
								kind = 12,
								uri = s_documentUri.ToString(),
								selectionRange = RangeOf(0, 0, 1),
							}
						),

						Payload(ItemShape("kept", s_documentUri.ToString())),
					];

			IReadOnlyList<HierarchyItem> items = await provider
				.PrepareCallHierarchyAsync(new HierarchyRequest(s_documentUri, Document, 15), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.AreEqual("kept", Assert.ContainsSingle(items).Name);
		}
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(27)]
	[DataRow(99)]
	public async Task PrepareCallHierarchyAsync_KeepsAnItemWhoseKindTheProtocolDoesNotDefineAsGeneric(int protocolKind)
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create();

		using (host)
		{
			pipeline.Response =
				(IReadOnlyList<HierarchyItemPayload>)
					[
						Payload(
							new
							{
								name = "future",
								kind = protocolKind,
								uri = s_documentUri.ToString(),
								range = RangeOf(0, 0, 1),
								selectionRange = RangeOf(0, 0, 1),
							}
						),
					];

			IReadOnlyList<HierarchyItem> items = await provider
				.PrepareCallHierarchyAsync(new HierarchyRequest(s_documentUri, Document, 15), TestContext.CancellationToken)
				.ConfigureAwait(false);

			HierarchyItem item = Assert.ContainsSingle(items);

			Assert.AreEqual("future", item.Name);
			Assert.AreSame(DocumentSymbolKind.Generic, item.Kind);
		}
	}

	[TestMethod]
	public async Task GetIncomingCallsAsync_SendsTheListedPayloadBackAndReadsTheCallersAndTheirRanges()
	{
		object? sent = null;

		object answer = new[]
		{
			new { from = ItemShape("main", Uri("main.lua"), line: 4), fromRanges = new[] { RangeOf(5, 2, 3), RangeOf(6, 2, 3) } },
		};

		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create(client =>
			client.SendRequestHandler = (method, parameters, _) =>
			{
				sent = parameters;

				return Task.FromResult<object?>(
					method == LspMethodNames.CallHierarchyIncomingCalls ? TestPayloads.Deserialize<CallHierarchyIncomingCallPayload[]>(answer) : null
				);
			}
		);

		using (host)
		{
			HierarchyItem item = await PreparedAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			IReadOnlyList<HierarchyCall>? calls = await provider.GetIncomingCallsAsync(item, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(((HierarchyOffer)item.Data!).Payload, ((HierarchyItemParams)sent!).Item);

			HierarchyCall call = Assert.ContainsSingle(calls!);

			Assert.AreEqual("main", call.Item.Name);
			Assert.HasCount(2, call.CallRanges);
			Assert.AreEqual(new TextPositionRange(new TextPosition(5, 2), new TextPosition(5, 3)), call.CallRanges[0]);
		}
	}

	[TestMethod]
	public async Task GetOutgoingCallsAsync_ReadsTheCalleesAndKeepsACallWhoseRangeIsUnusable()
	{
		object answer = new[]
		{
			new { to = ItemShape("helper", Uri("helper.lua")), fromRanges = new object[] { RangeOf(1, 0, 6) } },
			new { to = ItemShape("bare", Uri("bare.lua")), fromRanges = Array.Empty<object>() },
		};

		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create(client =>
			client.SendRequestHandler = (method, _, _) =>
				Task.FromResult<object?>(
					method == LspMethodNames.CallHierarchyOutgoingCalls ? TestPayloads.Deserialize<CallHierarchyOutgoingCallPayload[]>(answer) : null
				)
		);

		using (host)
		{
			HierarchyItem item = await PreparedAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			IReadOnlyList<HierarchyCall> calls = (await provider.GetOutgoingCallsAsync(item, TestContext.CancellationToken).ConfigureAwait(false))!;

			Assert.HasCount(2, calls);
			Assert.AreEqual("helper", calls[0].Item.Name);
			Assert.HasCount(1, calls[0].CallRanges);
			Assert.IsEmpty(calls[1].CallRanges);
		}
	}

	[TestMethod]
	public async Task GetSupertypesAsync_AndGetSubtypesAsync_SendTheirOwnRequestsAndReadTheItems()
	{
		var methods = new List<string>();

		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create(client =>
			client.SendRequestHandler = (method, _, _) =>
			{
				methods.Add(method);
				return Task.FromResult<object?>(TestPayloads.Deserialize<HierarchyItemPayload[]>(new[] { ItemShape(method, Uri("t.lua")) }));
			}
		);

		using (host)
		{
			HierarchyItem item = await PreparedAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			IReadOnlyList<HierarchyItem>? supertypes = await provider.GetSupertypesAsync(item, TestContext.CancellationToken).ConfigureAwait(false);
			IReadOnlyList<HierarchyItem>? subtypes = await provider.GetSubtypesAsync(item, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSequenceEqual([LspMethodNames.TypeHierarchySupertypes, LspMethodNames.TypeHierarchySubtypes], methods);

			Assert.AreEqual(LspMethodNames.TypeHierarchySupertypes, Assert.ContainsSingle(supertypes!).Name);
			Assert.AreEqual(LspMethodNames.TypeHierarchySubtypes, Assert.ContainsSingle(subtypes!).Name);
		}
	}

	[TestMethod]
	public async Task Expand_AForeignItemOrAnItemOfAnEarlierConnectionOrAServerWithoutTheFlag_AnswersNullWithoutARequest()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create();

		using (host)
		{
			var foreign = new HierarchyItem(
				name: "f",
				kind: DocumentSymbolKind.Function,
				documentUri: s_documentUri,
				range: default,
				selectionRange: default
			)
			{
				Data = new HierarchyOffer(new HierarchyItemPayload(), Owner: new object(), ConnectionGeneration: Generation),
			};

			var bare = new HierarchyItem(
				name: "b",
				kind: DocumentSymbolKind.Function,
				documentUri: s_documentUri,
				range: default,
				selectionRange: default
			);

			Assert.IsNull(await provider.GetIncomingCallsAsync(foreign, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.IsNull(await provider.GetSubtypesAsync(bare, TestContext.CancellationToken).ConfigureAwait(false));

			HierarchyItem listed = await PreparedAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			host.Client.ConnectionGeneration = Generation + 1;
			Assert.IsNull(await provider.GetOutgoingCallsAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));

			host.Client.ConnectionGeneration = Generation;
			host.Client.SupportsCallHierarchy = false;

			Assert.IsNull(await provider.GetIncomingCallsAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));

			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task Expand_WhenTheRequestFails_AnswersNull()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create();

		using (host)
		{
			HierarchyItem listed = await PreparedAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			host.Client.SendRequestHandler = (_, _, _) => throw new InvalidOperationException("The server fell over.");

			Assert.IsNull(await provider.GetIncomingCallsAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
		}
	}

	[TestMethod]
	public async Task Expand_AnAnswerOfJsonNull_ListsNothing()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, HierarchyProvider provider) = Create(client =>
			client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(null)
		);

		using (host)
		{
			HierarchyItem listed = await PreparedAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);
			Assert.IsEmpty((await provider.GetIncomingCallsAsync(listed, TestContext.CancellationToken).ConfigureAwait(false))!);
		}
	}

	public TestContext TestContext { get; set; } = null!;
}
