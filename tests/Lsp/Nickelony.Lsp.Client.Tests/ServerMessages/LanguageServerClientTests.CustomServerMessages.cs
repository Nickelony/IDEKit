using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Covers the handlers that a host registers by method name for the server messages the client does not handle itself.
/// </summary>
public sealed partial class LanguageServerClientTests
{
	private const string CustomMethod = "razor/provideDynamicFileInfo";

	[TestMethod]
	public async Task ServerMessageHandlers_RequestOfARegisteredMethod_ReachesTheHandlerAndItsAnswerReachesTheServer()
	{
		JsonElement? received = null;

		var hooks = new LanguageServerClientHooks
		{
			ServerMessageHandlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
			{
				[CustomMethod] = (parameters, _) =>
				{
					received = parameters;
					return Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { text = "answered" }));
				},
			},
		};

		await using ScriptedClient scripted = await ScriptedClient.StartAsync(hooks: hooks).ConfigureAwait(false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(41, CustomMethod, """{"document":"file:///a.razor","version":3}"""));

		string written = await WaitForWrittenTextAsync(scripted.Server.Recording, "\"text\":\"answered\"").ConfigureAwait(false);

		JsonElement response = ReadResponse(written, id: 41);

		Assert.AreEqual("answered", response.GetProperty("result").GetProperty("text").GetString());
		Assert.AreEqual("file:///a.razor", received?.GetProperty("document").GetString());
		Assert.AreEqual(3, received?.GetProperty("version").GetInt32());
	}

	[TestMethod]
	public async Task ServerMessageHandlers_NotificationOfARegisteredMethod_ReachesTheHandlerAndSendsNoAnswer()
	{
		var seen = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);

		var hooks = new LanguageServerClientHooks
		{
			ServerMessageHandlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
			{
				["eslint/status"] = (parameters, _) =>
				{
					seen.TrySetResult(parameters);
					return Task.FromResult<JsonElement?>(null);
				},
			},
		};

		await using ScriptedClient scripted = await ScriptedClient.StartAsync(hooks: hooks).ConfigureAwait(false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildNotification("eslint/status", """{"state":"ok"}"""));

		JsonElement parameters = await seen.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual("ok", parameters.GetProperty("state").GetString());

		// A request after the notification is answered, so the notification before it has been read and left no response.
		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(42, "workspace/workspaceFolders", "null"));
		string written = await WaitForWrittenTextAsync(scripted.Server.Recording, "\"id\":42").ConfigureAwait(false);

		Assert.HasCount(1, JsonRpcFrameTestHelpers.ExtractWrittenMessages(written).Where(message => message.Method is null));
	}

	[TestMethod]
	public async Task ServerMessageHandlers_RequestOfAMethodWithoutAHandler_AnswersMethodNotFound()
	{
		var hooks = new LanguageServerClientHooks
		{
			ServerMessageHandlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
			{
				[CustomMethod] = (_, _) => Task.FromResult<JsonElement?>(null),
			},
		};

		await using ScriptedClient scripted = await ScriptedClient.StartAsync(hooks: hooks).ConfigureAwait(false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(43, "typescript/unknown", "{}"));

		string written = await WaitForWrittenTextAsync(scripted.Server.Recording, "\"id\":43").ConfigureAwait(false);

		Assert.AreEqual(-32601, ReadResponse(written, id: 43).GetProperty("error").GetProperty("code").GetInt32());
	}

	[TestMethod]
	public async Task ServerMessageHandlers_RequestWithoutAHandlerAndWithoutAnyHook_AnswersMethodNotFound()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(44, CustomMethod, "{}"));

		string written = await WaitForWrittenTextAsync(scripted.Server.Recording, "\"id\":44").ConfigureAwait(false);

		Assert.AreEqual(-32601, ReadResponse(written, id: 44).GetProperty("error").GetProperty("code").GetInt32());
	}

	[TestMethod]
	public async Task ServerMessageHandlers_ParametersOfEveryShape_ReachTheHandlerAsRawJson()
	{
		var shapes = new List<string>();

		var hooks = new LanguageServerClientHooks
		{
			ServerMessageHandlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
			{
				[CustomMethod] = (parameters, _) =>
				{
					lock (shapes)
						shapes.Add(parameters.GetRawText());

					return Task.FromResult<JsonElement?>(null);
				},
			},
		};

		await using ScriptedClient scripted = await ScriptedClient.StartAsync(hooks: hooks).ConfigureAwait(false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(45, CustomMethod, """[1,"two"]"""));
		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(46, CustomMethod, "null"));

		scripted.Server.Responses.Push(
			JsonRpcFrameTestHelpers.BuildRawFrame("""{"jsonrpc":"2.0","id":48,"method":"razor/provideDynamicFileInfo"}""")
		);

		await WaitForWrittenTextAsync(scripted.Server.Recording, "\"id\":48").ConfigureAwait(false);

		lock (shapes)
			Assert.AreSequenceEqual(new[] { "[1,\"two\"]", "null", "null" }.Order(StringComparer.Ordinal), shapes.Order(StringComparer.Ordinal));
	}

	[TestMethod]
	public async Task ServerMessageHandlers_HandlerThatThrows_AnswersInternalErrorWithoutTheExceptionText()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		var hooks = new LanguageServerClientHooks
		{
			ServerMessageHandlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
			{
				[CustomMethod] = static (_, _) => throw new InvalidOperationException("secret host detail"),
			},
		};

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(hooks: hooks, logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(49, CustomMethod, "{}"));

		string written = await WaitForWrittenTextAsync(scripted.Server.Recording, "\"id\":49").ConfigureAwait(false);
		JsonElement error = ReadResponse(written, id: 49).GetProperty("error");

		Assert.AreEqual(-32603, error.GetProperty("code").GetInt32());
		Assert.DoesNotContain("secret host detail", written);

		Assert.Contains(
			log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains(CustomMethod, StringComparison.Ordinal),
			logger.Logs
		);
	}

	[TestMethod]
	public async Task ServerMessageHandlers_RequestFromAConnectionThatNoLongerAcceptsServerMessages_IsDroppedAndAnsweredWithNull()
	{
		int calls = 0;
		bool accepting = true;

		var hooks = new LanguageServerClientHooks
		{
			ServerMessageHandlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
			{
				[CustomMethod] = (_, _) =>
				{
					Interlocked.Increment(ref calls);
					return Task.FromResult<JsonElement?>(null);
				},
			},
		};

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(hooks: hooks, serverMessageGate: _ => Volatile.Read(ref accepting))
			.ConfigureAwait(false);

		Volatile.Write(ref accepting, false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(50, CustomMethod, "{}"));

		string written = await WaitForWrittenTextAsync(scripted.Server.Recording, "\"id\":50").ConfigureAwait(false);

		Assert.AreEqual(JsonValueKind.Null, ReadResponse(written, id: 50).GetProperty("result").ValueKind);
		Assert.AreEqual(0, Volatile.Read(ref calls));
	}

	[TestMethod]
	public async Task ServerMessageHandlers_HandlerThatWaitsWhenItsSessionStops_IsCanceled()
	{
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var hooks = new LanguageServerClientHooks
		{
			ServerMessageHandlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
			{
				[CustomMethod] = async (_, cancellationToken) =>
				{
					entered.TrySetResult();

					try
					{
						await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
					}
					catch (OperationCanceledException)
					{
						canceled.TrySetResult();
						throw;
					}

					return null;
				},
			},
		};

		await using ScriptedClient scripted = await ScriptedClient.StartAsync(hooks: hooks).ConfigureAwait(false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(52, CustomMethod, "{}"));
		await entered.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		await scripted.Client.StopAsync(CancellationToken.None).ConfigureAwait(false);

		await canceled.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
	}

	[TestMethod]
	public void ServerMessageHandlers_NamesTheClientAnswersItself_AreRejected()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			new LanguageServerClientHooks
			{
				ServerMessageHandlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
				{
					["workspace/applyEdit"] = static (_, _) => Task.FromResult<JsonElement?>(null),
				},
			}
		);

		Assert.AreEqual("ServerMessageHandlers", exception.ParamName);
		Assert.Contains("workspace/applyEdit", exception.Message);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("rpc.on")]
	public void ServerMessageHandlers_UnusableMethodName_IsRejected(string method)
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new LanguageServerClientHooks
			{
				ServerMessageHandlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
				{
					[method] = static (_, _) => Task.FromResult<JsonElement?>(null),
				},
			}
		);
	}

	[TestMethod]
	public void ServerMessageHandlers_NullHandler_IsRejected()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new LanguageServerClientHooks
			{
				ServerMessageHandlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>> { [CustomMethod] = null! },
			}
		);
	}

	[TestMethod]
	public void ServerMessageHandlers_Assigned_IsCopied()
	{
		var handlers = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
		{
			[CustomMethod] = static (_, _) => Task.FromResult<JsonElement?>(null),
		};

		var hooks = new LanguageServerClientHooks { ServerMessageHandlers = handlers };

		handlers["eslint/status"] = static (_, _) => Task.FromResult<JsonElement?>(null);

		Assert.HasCount(1, hooks.ServerMessageHandlers!);
	}

	[TestMethod]
	public void ServerMessageHandlers_ReservedNames_AreTheMethodsTheRpcTargetDeclares()
	{
		string[] declared =
		[
			.. typeof(ClientRpcTarget)
				.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
				.SelectMany(static method =>
					System.Reflection.CustomAttributeExtensions.GetCustomAttributes<StreamJsonRpc.JsonRpcMethodAttribute>(method)
				)
				.Select(static attribute => attribute.Name!)
				.Order(StringComparer.Ordinal),
		];

		Assert.AreSequenceEqual(declared, ServerMessageHandlerValidation.ClientMethods.Order(StringComparer.Ordinal));
	}

	private static JsonElement ReadResponse(string writtenText, int id)
	{
		foreach ((string? method, string bodyJson) in JsonRpcFrameTestHelpers.ExtractWrittenMessages(writtenText))
		{
			if (method is not null)
				continue;

			using var document = JsonDocument.Parse(bodyJson);

			if (document.RootElement.TryGetProperty("id", out JsonElement idElement) && idElement.TryGetInt32(out int responseId) && responseId == id)
				return document.RootElement.Clone();
		}

		throw new AssertFailedException($"The client wrote no response with the id {id}. Written: {writtenText}");
	}
}
