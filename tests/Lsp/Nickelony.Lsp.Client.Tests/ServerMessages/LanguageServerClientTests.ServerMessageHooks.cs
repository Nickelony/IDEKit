using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	/// <summary>
	/// Starts a client whose server the test scripts: the test pushes the frames the JSON-RPC connection reads
	/// and inspects the frames it writes, and the client has the given hooks.
	/// </summary>
	private static async Task<(
		LanguageServerClient Client,
		ScriptedServerFrameStream Server,
		RecordingStream Output,
		RecordingLogger Logger
	)> StartHookedClientAsync(LanguageServerClientHooks hooks)
	{
		var logger = new RecordingLogger(LogLevel.Debug);

		ScriptedClient scripted = await ScriptedClient
			.StartAsync(s_briefTeardownClientOptions, logger: logger.CreateLogger<LanguageServerClient>(), hooks: hooks)
			.ConfigureAwait(false);

		return (scripted.Client, scripted.Server.Responses, scripted.Server.Recording, logger);
	}

	private static async Task<JsonElement> AwaitResponseAsync(RecordingStream hostOutputStream, int id)
	{
		await TestPolling
			.UntilAsync(
				() => JsonRpcFrameTestHelpers.ExtractWrittenMessages(hostOutputStream.GetWrittenText()).Any(message => message.Method is null),
				TimeSpan.FromSeconds(5),
				$"The client should answer request {id}."
			)
			.ConfigureAwait(false);

		(string? _, string bodyJson) = JsonRpcFrameTestHelpers
			.ExtractWrittenMessages(hostOutputStream.GetWrittenText())
			.Single(message => message.Method is null);

		using var document = JsonDocument.Parse(bodyJson);

		Assert.AreEqual(id, document.RootElement.GetProperty("id").GetInt32(), bodyJson);
		Assert.IsFalse(document.RootElement.TryGetProperty("error", out _), bodyJson);

		return document.RootElement.Clone();
	}

	private static async Task<int> AwaitWrittenRequestIdAsync(RecordingStream hostOutputStream, string method)
	{
		await TestPolling
			.UntilAsync(
				() => JsonRpcFrameTestHelpers.ExtractWrittenMessages(hostOutputStream.GetWrittenText()).Any(message => message.Method == method),
				TimeSpan.FromSeconds(5),
				$"The client should send {method}."
			)
			.ConfigureAwait(false);

		string bodyJson = JsonRpcFrameTestHelpers
			.ExtractWrittenMessages(hostOutputStream.GetWrittenText())
			.First(message => message.Method == method)
			.BodyJson;

		using var document = JsonDocument.Parse(bodyJson);

		return document.RootElement.GetProperty("id").GetInt32();
	}

	[TestMethod]
	public async Task ServerMessageHook_ShowMessage_ReceivesTheNotificationAndTheLoggerStaysSilent()
	{
		var received = new TaskCompletionSource<WindowMessageParams>(TaskCreationOptions.RunContinuationsAsynchronously);

		(LanguageServerClient client, ScriptedServerFrameStream server, RecordingStream output, RecordingLogger logger) =
			await StartHookedClientAsync(new LanguageServerClientHooks { ShowMessage = message => received.TrySetResult(message) });

		using (server)
		{
			using (output)
			{
				using (logger)
				{
					await using (client)
					{
						server.Push(
							JsonRpcFrameTestHelpers.BuildNotification("window/showMessage", """{ "type": 2, "message": "Project load finished" }""")
						);

						WindowMessageParams message = await received
							.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken)
							.ConfigureAwait(false);

						Assert.AreEqual(MessageType.Warning, message.Type);
						Assert.AreEqual("Project load finished", message.Message);
						Assert.DoesNotContain(static log => log.Contains("[LS window/showMessage]", StringComparison.Ordinal), logger.Logs);
					}
				}
			}
		}
	}

	[TestMethod]
	public async Task ServerMessageHook_ShowMessageRequestAsync_AnswersTheRequestWithTheChosenAction()
	{
		(LanguageServerClient client, ScriptedServerFrameStream server, RecordingStream output, RecordingLogger logger) =
			await StartHookedClientAsync(
				new LanguageServerClientHooks
				{
					ShowMessageRequestAsync = (parameters, _) => Task.FromResult<MessageActionItemPayload?>(parameters.Actions![1]),
				}
			);

		using (server)
		{
			using (output)
			{
				using (logger)
				{
					await using (client)
					{
						server.Push(
							JsonRpcFrameTestHelpers.BuildRequest(
								21,
								"window/showMessageRequest",
								"""{ "type": 3, "message": "Reload the project?", "actions": [ { "title": "Yes" }, { "title": "No" } ] }"""
							)
						);

						JsonElement response = await AwaitResponseAsync(output, 21).ConfigureAwait(false);

						Assert.AreEqual("No", response.GetProperty("result").GetProperty("title").GetString());
					}
				}
			}
		}
	}

	[TestMethod]
	public async Task ServerMessageHook_ShowMessageRequestAsyncWithABadAction_SkipsItInsteadOfFailingTheRequest()
	{
		IReadOnlyList<MessageActionItemPayload>? offered = null;

		(LanguageServerClient client, ScriptedServerFrameStream server, RecordingStream output, RecordingLogger logger) =
			await StartHookedClientAsync(
				new LanguageServerClientHooks
				{
					ShowMessageRequestAsync = (parameters, _) =>
					{
						offered = parameters.Actions;
						return Task.FromResult<MessageActionItemPayload?>(parameters.Actions![1]);
					},
				}
			);

		using (server)
		{
			using (output)
			{
				using (logger)
				{
					await using (client)
					{
						server.Push(
							JsonRpcFrameTestHelpers.BuildRequest(
								23,
								"window/showMessageRequest",
								"""{ "type": 3, "message": "Reload the project?", "actions": [ null, { "title": "Yes" }, 7, { "title": "No" } ] }"""
							)
						);

						JsonElement response = await AwaitResponseAsync(output, 23).ConfigureAwait(false);

						Assert.AreSequenceEqual(["Yes", "No"], offered!.Select(static action => action.Title));
						Assert.AreEqual("No", response.GetProperty("result").GetProperty("title").GetString());

						Assert.Contains(static log => log.Contains("Skipping a null MessageActionItemPayload element.", StringComparison.Ordinal), logger.Logs);
						Assert.Contains(static log => log.Contains("Skipping a malformed MessageActionItemPayload element.", StringComparison.Ordinal), logger.Logs);
					}
				}
			}
		}
	}

	[TestMethod]
	public async Task ServerMessageHook_ShowMessageRequestAsyncWithoutAHook_AnswersNullInsteadOfAnError()
	{
		(LanguageServerClient client, ScriptedServerFrameStream server, RecordingStream output, RecordingLogger logger) =
			await StartHookedClientAsync(new LanguageServerClientHooks());

		using (server)
		{
			using (output)
			{
				using (logger)
				{
					await using (client)
					{
						server.Push(
							JsonRpcFrameTestHelpers.BuildRequest(
								22,
								"window/showMessageRequest",
								"""{ "type": 3, "message": "Reload?", "actions": [ { "title": "Yes" } ] }"""
							)
						);

						JsonElement response = await AwaitResponseAsync(output, 22).ConfigureAwait(false);

						Assert.AreEqual(JsonValueKind.Null, response.GetProperty("result").ValueKind);
					}
				}
			}
		}
	}

	[TestMethod]
	public async Task ServerMessageHook_Progress_ReceivesTheWorkDoneReportsInOrder()
	{
		var reports = new List<ProgressParams>();
		var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		(LanguageServerClient client, ScriptedServerFrameStream server, RecordingStream output, RecordingLogger logger) =
			await StartHookedClientAsync(
				new LanguageServerClientHooks
				{
					Progress = progress =>
					{
						lock (reports)
							reports.Add(progress);

						if (progress.Value.Kind == "end")
							ended.TrySetResult(true);
					},
				}
			);

		using (server)
		{
			using (output)
			{
				using (logger)
				{
					await using (client)
					{
						server.Push(JsonRpcFrameTestHelpers.BuildRequest(23, "window/workDoneProgress/create", """{ "token": "load" }"""));

						server.Push(
							JsonRpcFrameTestHelpers.BuildNotification(
								"$/progress",
								"""{ "token": "load", "value": { "kind": "begin", "title": "Loading projects", "percentage": 0 } }"""
							)
						);

						server.Push(
							JsonRpcFrameTestHelpers.BuildNotification(
								"$/progress",
								"""{ "token": "load", "value": { "kind": "report", "message": "1/2", "percentage": 50 } }"""
							)
						);

						server.Push(JsonRpcFrameTestHelpers.BuildNotification("$/progress", """{ "token": "load", "value": { "kind": "end" } }"""));

						await ended.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

						lock (reports)
						{
							Assert.AreSequenceEqual(["begin", "report", "end"], [.. reports.Select(static report => report.Value.Kind)]);
							Assert.AreEqual(50, reports[1].Value.Percentage);
							Assert.AreEqual("Loading projects", reports[0].Value.Title);
						}
					}
				}
			}
		}
	}

	[TestMethod]
	public async Task ServerMessageHook_ApplyWorkspaceEditAsync_AnswersTheRequestWithTheAnswerOfTheHook()
	{
		ApplyWorkspaceEditParams? received = null;

		(LanguageServerClient client, ScriptedServerFrameStream server, RecordingStream output, RecordingLogger logger) =
			await StartHookedClientAsync(
				new LanguageServerClientHooks
				{
					ApplyWorkspaceEditAsync = (parameters, _) =>
					{
						received = parameters;
						return Task.FromResult(new ApplyWorkspaceEditResponse(Applied: true));
					},
				}
			);

		using (server)
		{
			using (output)
			{
				using (logger)
				{
					await using (client)
					{
						server.Push(
							JsonRpcFrameTestHelpers.BuildRequest(
								24,
								"workspace/applyEdit",

								"""
									{
									  "label": "Remove trailing spaces",
									  "edit": { "changes": { "file:///C:/Workspace/a.lua": [ { "range": { "start": { "line": 0, "character": 3 }, "end": { "line": 0, "character": 4 } }, "newText": "" } ] } }
									}
								"""
							)
						);

						JsonElement response = await AwaitResponseAsync(output, 24).ConfigureAwait(false);

						Assert.IsTrue(response.GetProperty("result").GetProperty("applied").GetBoolean());
						Assert.AreEqual("Remove trailing spaces", received?.Label);

						IReadOnlyDictionary<string, IReadOnlyList<TextEditPayload>?>? changes = received?.Edit.Changes;

						Assert.IsNotNull(changes);
						Assert.AreEqual("", changes.Values.Single()![0].NewText);
					}
				}
			}
		}
	}

	[TestMethod]
	public async Task ServerMessageHook_ApplyWorkspaceEditAsync_IsAnsweredWhileARequestOfTheHostIsOutstanding()
	{
		var applied = new TaskCompletionSource<ApplyWorkspaceEditParams>(TaskCreationOptions.RunContinuationsAsynchronously);

		(LanguageServerClient client, ScriptedServerFrameStream server, RecordingStream output, RecordingLogger logger) =
			await StartHookedClientAsync(
				new LanguageServerClientHooks
				{
					ApplyWorkspaceEditAsync = (parameters, _) =>
					{
						applied.TrySetResult(parameters);
						return Task.FromResult(new ApplyWorkspaceEditResponse(Applied: true));
					},
				}
			);

		using (server)
		{
			using (output)
			{
				using (logger)
				{
					await using (client)
					{
						// A language server that runs a command asks the client to apply an edit before it answers the command.
						Task<JsonElement?> command = client.SendRequestAsync<JsonElement?>(
							"workspace/executeCommand",
							new ExecuteCommandParams("lua.removeSpace", null),
							CancellationToken.None
						);

						int commandId = await AwaitWrittenRequestIdAsync(output, "workspace/executeCommand").ConfigureAwait(false);

						server.Push(
							JsonRpcFrameTestHelpers.BuildRequest(
								41,
								"workspace/applyEdit",
								"""{ "label": "Remove trailing spaces", "edit": { "changes": {} } }"""
							)
						);

						JsonElement response = await AwaitResponseAsync(output, 41).ConfigureAwait(false);

						Assert.IsTrue(response.GetProperty("result").GetProperty("applied").GetBoolean());
						Assert.AreEqual("Remove trailing spaces", (await applied.Task.ConfigureAwait(false)).Label);
						Assert.IsFalse(command.IsCompleted, "The command request is still outstanding while the client answers the edit.");

						server.Push(JsonRpcFrameTestHelpers.BuildResultResponse(commandId, "null"));

						Assert.IsNull(await command.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false));
					}
				}
			}
		}
	}

	[TestMethod]
	public async Task ServerMessageHook_ShowMessage_RunsOneAtATimeOnAPoolThread_AndLaterServerMessagesWaitForIt()
	{
		var firstEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var secondEnded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var release = new ManualResetEventSlim();
		var order = new List<string>();

		bool firstOnPoolThread = false;

		(LanguageServerClient client, ScriptedServerFrameStream server, RecordingStream output, RecordingLogger logger) =
			await StartHookedClientAsync(
				new LanguageServerClientHooks
				{
					ShowMessage = message =>
					{
						lock (order)
							order.Add("start " + message.Message);

						if (message.Message == "first")
						{
							firstOnPoolThread = Thread.CurrentThread.IsThreadPoolThread;
							firstEntered.TrySetResult(true);
							release.Wait(TimeSpan.FromSeconds(10));
						}

						lock (order)
							order.Add("end " + message.Message);

						if (message.Message == "second")
							secondEnded.TrySetResult(true);
					},
				}
			);

		using (server)
		{
			using (output)
			{
				using (logger)
				{
					await using (client)
					{
						server.Push(JsonRpcFrameTestHelpers.BuildNotification("window/showMessage", """{ "type": 3, "message": "first" }"""));
						server.Push(JsonRpcFrameTestHelpers.BuildNotification("window/showMessage", """{ "type": 3, "message": "second" }"""));

						await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
						await Task.Delay(TimeSpan.FromMilliseconds(300.0), TestContext.CancellationToken).ConfigureAwait(false);

						// The later server message waits for the hook that is still running.
						lock (order)
							Assert.AreSequenceEqual(["start first"], order);

						// The answer to a request of the host does not wait for it.
						Task<JsonElement?> command = client.SendRequestAsync<JsonElement?>(
							"workspace/executeCommand",
							new ExecuteCommandParams("lua.removeSpace", null),
							CancellationToken.None
						);

						int commandId = await AwaitWrittenRequestIdAsync(output, "workspace/executeCommand").ConfigureAwait(false);

						server.Push(JsonRpcFrameTestHelpers.BuildResultResponse(commandId, "null"));

						Assert.IsNull(await command.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false));

						release.Set();
						await secondEnded.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

						lock (order)
							Assert.AreSequenceEqual(["start first", "end first", "start second", "end second"], order);

						Assert.IsTrue(firstOnPoolThread);
					}
				}
			}
		}
	}

	[TestMethod]
	public async Task ServerMessageHook_ApplyWorkspaceEditAsyncWithoutAHook_AnswersThatNothingWasApplied()
	{
		(LanguageServerClient client, ScriptedServerFrameStream server, RecordingStream output, RecordingLogger logger) =
			await StartHookedClientAsync(new LanguageServerClientHooks());

		using (server)
		{
			using (output)
			{
				using (logger)
				{
					await using (client)
					{
						server.Push(JsonRpcFrameTestHelpers.BuildRequest(25, "workspace/applyEdit", """{ "edit": { "changes": {} } }"""));

						JsonElement response = await AwaitResponseAsync(output, 25).ConfigureAwait(false);

						Assert.IsFalse(response.GetProperty("result").GetProperty("applied").GetBoolean());
					}
				}
			}
		}
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditHook_WhenItsSessionStops_IsCanceledAndTheNextSessionCanApplyEdits()
	{
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		int calls = 0;

		var hooks = new LanguageServerClientHooks
		{
			ApplyWorkspaceEditAsync = async (_, cancellationToken) =>
			{
				if (Interlocked.Increment(ref calls) > 1)
					return new ApplyWorkspaceEditResponse(Applied: true, null);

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

				return new ApplyWorkspaceEditResponse(Applied: true, null);
			},
		};

		await using ScriptedClient scripted = await ScriptedClient.StartAsync(hooks: hooks).ConfigureAwait(false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(70, "workspace/applyEdit", """{ "edit": { "changes": {} } }"""));
		await entered.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		// The hook waits on the user when the server stops, so ending the session is what releases it.
		await scripted.Client.StopAsync(CancellationToken.None).ConfigureAwait(false);
		await canceled.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Task<LanguageServerStartupResult> start = scripted.Client.EnsureStartedAsync(CancellationToken.None);

		await CompleteScriptedStartupAsync(
				startTask: start,
				attempts: scripted.Attempts,
				attemptIndex: 1,
				initializeResultJson: ReadyCapabilitiesJson
			)
			.ConfigureAwait(false);

		scripted.Attempts[1].Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(71, "workspace/applyEdit", """{ "edit": { "changes": {} } }"""));

		string written = await WaitForWrittenTextAsync(scripted.Attempts[1].Recording, "\"id\":71").ConfigureAwait(false);

		Assert.IsTrue(ReadResponse(written, id: 71).GetProperty("result").GetProperty("applied").GetBoolean());
	}
}
