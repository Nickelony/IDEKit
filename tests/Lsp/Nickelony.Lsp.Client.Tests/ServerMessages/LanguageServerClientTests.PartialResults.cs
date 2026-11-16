using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	private static string SymbolArrayJson(params string[] names)
	{
		const string Range = """{"start":{"line":1,"character":0},"end":{"line":1,"character":3}}""";

		return "["
			+ string.Join(
				",",

				names.Select(name =>
					"{\"name\":\"" + name + "\",\"kind\":12,\"location\":{\"uri\":\"file:///work/" + name + ".test\",\"range\":" + Range + "}}"
				)
			)
			+ "]";
	}

	private static string ProgressJson(string token, string valueJson) => "{\"token\":\"" + token + "\",\"value\":" + valueJson + "}";

	[TestMethod]
	public async Task SubscribePartialResults_ReceivesTheBatchesOfTheTokenBeforeTheResponseCompletesTheRequest()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		var batches = new List<string[]>();

		using IDisposable subscription = client.SubscribePartialResults<WorkspaceSymbolResponse>(
			"symbols-1",
			response => batches.Add([.. response.Symbols.Select(symbol => symbol.Name!)])
		);

		Task<WorkspaceSymbolResponse?> request = client.RequestWorkspaceSymbolAsync(
			new WorkspaceSymbolParams("a") { PartialResultToken = "symbols-1" },
			CancellationToken.None
		);

		int requestId = await AwaitWrittenRequestIdAsync(scripted.Server.Recording, LspMethodNames.WorkspaceSymbol).ConfigureAwait(false);

		Assert.Contains(
			"\"partialResultToken\":\"symbols-1\"",

			JsonRpcFrameTestHelpers
				.ExtractWrittenMessages(scripted.Server.Recording.GetWrittenText())
				.Last(message => message.Method == LspMethodNames.WorkspaceSymbol)
				.BodyJson
		);

		ScriptedServerFrameStream server = scripted.Server.Responses;

		server.Push(JsonRpcFrameTestHelpers.BuildNotification("$/progress", ProgressJson("symbols-1", SymbolArrayJson("alpha", "beta"))));
		server.Push(JsonRpcFrameTestHelpers.BuildNotification("$/progress", ProgressJson("symbols-1", SymbolArrayJson("gamma"))));
		server.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, "[]"));

		WorkspaceSymbolResponse? response = await request.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		// The notifications precede the response on the wire, so both batches arrived by the time the request completed.
		Assert.IsEmpty(response!.Symbols);
		Assert.HasCount(2, batches);
		Assert.AreSequenceEqual(["alpha", "beta"], batches[0]);
		Assert.AreSequenceEqual(["gamma"], batches[1]);
	}

	[TestMethod]
	public async Task SubscribePartialResults_AManyBatchesOfOneToken_ArriveInOrderAndAllBeforeTheResponse()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		var names = new List<string>();

		using IDisposable subscription = client.SubscribePartialResults<WorkspaceSymbolResponse>(
			"symbols-2",
			response => names.AddRange(response.Symbols.Select(symbol => symbol.Name!))
		);

		Task<WorkspaceSymbolResponse?> request = client.RequestWorkspaceSymbolAsync(
			new WorkspaceSymbolParams("a") { PartialResultToken = "symbols-2" },
			CancellationToken.None
		);

		int requestId = await AwaitWrittenRequestIdAsync(scripted.Server.Recording, LspMethodNames.WorkspaceSymbol).ConfigureAwait(false);

		const int Count = 200;

		for (int index = 0; index < Count; index++)
		{
			scripted.Server.Responses.Push(
				JsonRpcFrameTestHelpers.BuildNotification("$/progress", ProgressJson("symbols-2", SymbolArrayJson($"s{index}")))
			);
		}

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, "[]"));

		await request.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreSequenceEqual([.. Enumerable.Range(0, Count).Select(index => $"s{index}")], [.. names]);
	}

	[TestMethod]
	public async Task SubscribePartialResults_AfterTheSubscriptionIsDisposed_DeliversNothing()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		int deliveries = 0;

		IDisposable subscription = scripted.Client.SubscribePartialResults<WorkspaceSymbolResponse>("symbols-3", _ => deliveries++);

		subscription.Dispose();

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildNotification("$/progress", ProgressJson("symbols-3", SymbolArrayJson("alpha"))));

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, deliveries);
	}

	[TestMethod]
	public async Task SubscribePartialResults_ATokenThatIsAlreadySubscribed_Throws()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		using IDisposable first = scripted.Client.SubscribePartialResults<WorkspaceSymbolResponse>("symbols-4", _ => { });

		Assert.ThrowsExactly<InvalidOperationException>(() =>
			scripted.Client.SubscribePartialResults<WorkspaceSymbolResponse>("symbols-4", _ => { })
		);

		first.Dispose();

		scripted.Client.SubscribePartialResults<WorkspaceSymbolResponse>("symbols-4", _ => { }).Dispose();
	}

	[TestMethod]
	public async Task SubscribePartialResults_RejectsBadArgumentsAndADisposedClient()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		Assert.ThrowsExactly<ArgumentNullException>(() => scripted.Client.SubscribePartialResults<WorkspaceSymbolResponse>(null!, _ => { }));
		Assert.ThrowsExactly<ArgumentException>(() => scripted.Client.SubscribePartialResults<WorkspaceSymbolResponse>(" ", _ => { }));
		Assert.ThrowsExactly<ArgumentNullException>(() => scripted.Client.SubscribePartialResults<WorkspaceSymbolResponse>("t", null!));

		await scripted.Client.DisposeAsync().ConfigureAwait(false);

		Assert.ThrowsExactly<ObjectDisposedException>(() => scripted.Client.SubscribePartialResults<WorkspaceSymbolResponse>("t", _ => { }));
	}
}
