using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class ClientRpcTargetHooksTests
{
	private const long Generation = 3;

	public TestContext TestContext { get; set; } = null!;

	private static readonly ApplyWorkspaceEditParams s_edit = new("Fix", new WorkspaceEditPayload(changes: null, documentChanges: null));

	/// <summary>
	/// A target over the real collaborators and the given hooks, whose server-message gate the test flips.
	/// </summary>
	private sealed class TestHost : IDisposable
	{
		private bool _gateOpen = true;
		private readonly CancellationTokenSource _sessionEnd = new();

		internal TestHost(LanguageServerClientHooks? hooks = null)
		{
			Logger = new RecordingLogger(LogLevel.Debug);

			Host = new ClientCollaboratorTestHost(
				Logger,
				canAcceptServerMessagesForGeneration: generation => _gateOpen && generation == Generation,
				hooks: hooks ?? new LanguageServerClientHooks()
			);

			Target = new ClientRpcTarget(
				context: Host.Context,
				serverMessageRouter: Host.Router,
				settingsSnapshotCache: Host.SettingsCache,
				messageOptions: LspSerialization.ForMessages(Logger),
				connectionGeneration: Generation,
				sessionEnded: _sessionEnd.Token
			);
		}

		internal RecordingLogger Logger { get; }

		internal ClientCollaboratorTestHost Host { get; }

		internal ClientRpcTarget Target { get; }

		internal void CloseGate() => _gateOpen = false;

		internal Task EndSessionAsync() => _sessionEnd.CancelAsync();

		public void Dispose()
		{
			_sessionEnd.Dispose();

			Host.Router.CompleteSignalChannels();
			Host.Subscribers.Complete();
			Task.WhenAll(Host.Router.DiagnosticsCoalescerTask, Host.Router.ServerMessageDispatcherTask).Wait(TestPolling.DefaultTimeout);
			Logger.Dispose();
		}
	}

	private static JsonElement Parse(string json)
	{
		using var document = JsonDocument.Parse(json);
		return document.RootElement.Clone();
	}

	[TestMethod]
	public async Task ShowDocument_WithAHook_HandsTheRequestToTheHookAndAnswersItsResult()
	{
		var received = new List<ShowDocumentParams>();

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ShowDocumentAsync = (parameters, _) =>
				{
					received.Add(parameters);
					return Task.FromResult(true);
				},
			}
		);

		var request = new ShowDocumentParams(Uri: "file:///a.cs", External: false, TakeFocus: true, Selection: null);

		ShowDocumentResponse result = await fixture.Target.ShowDocumentAsync(request, CancellationToken.None);

		Assert.IsTrue(result.Success);
		Assert.AreEqual(request, Assert.ContainsSingle(received));
	}

	[TestMethod]
	public async Task ShowDocument_WithoutAHook_AnswersAFailure()
	{
		using var fixture = new TestHost();

		ShowDocumentResponse result = await fixture.Target.ShowDocumentAsync(
			new ShowDocumentParams(Uri: "file:///a.cs", External: null, TakeFocus: null, Selection: null),
			CancellationToken.None
		);

		Assert.IsFalse(result.Success);
	}

	[TestMethod]
	public async Task ShowDocument_WhenTheHookThrows_LogsItAndAnswersAFailure()
	{
		using var fixture = new TestHost(
			new LanguageServerClientHooks { ShowDocumentAsync = static (_, _) => throw new InvalidOperationException("Host failure.") }
		);

		ShowDocumentResponse result = await fixture.Target.ShowDocumentAsync(
			new ShowDocumentParams(Uri: "file:///a.cs", External: null, TakeFocus: null, Selection: null),
			CancellationToken.None
		);

		Assert.IsFalse(result.Success);
		Assert.IsTrue(fixture.Logger.HasEntryAtLeast(LogLevel.Warning));
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	public async Task ShowDocument_WithoutAUri_AnswersAFailureWithoutReachingTheHook(string? uri)
	{
		int calls = 0;

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ShowDocumentAsync = (_, _) =>
				{
					calls++;
					return Task.FromResult(true);
				},
			}
		);

		ShowDocumentResponse result = await fixture.Target.ShowDocumentAsync(
			new ShowDocumentParams(Uri: uri, External: null, TakeFocus: null, Selection: null),
			CancellationToken.None
		);

		Assert.IsFalse(result.Success);
		Assert.AreEqual(0, calls);
		Assert.IsFalse(fixture.Logger.HasEntryAtLeast(LogLevel.Warning));
	}

	[TestMethod]
	public async Task ShowDocument_FromAStaleConnection_DoesNotReachTheHook()
	{
		int calls = 0;

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ShowDocumentAsync = (_, _) =>
				{
					calls++;
					return Task.FromResult(true);
				},
			}
		);

		fixture.CloseGate();

		ShowDocumentResponse result = await fixture.Target.ShowDocumentAsync(
			new ShowDocumentParams(Uri: "file:///a.cs", External: null, TakeFocus: null, Selection: null),
			CancellationToken.None
		);

		Assert.IsFalse(result.Success);
		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public void TelemetryEvent_WithAHook_HandsThePayloadToTheHookInsteadOfTheLogger()
	{
		var received = new List<JsonElement>();
		using var fixture = new TestHost(new LanguageServerClientHooks { TelemetryEvent = received.Add });

		fixture.Target.TelemetryEvent(Parse("""{"event":"startup"}"""));

		Assert.AreEqual("startup", Assert.ContainsSingle(received).GetProperty("event").GetString());
		Assert.IsEmpty(fixture.Logger.Logs);
	}

	[TestMethod]
	public void TelemetryEvent_WhenTheHookThrows_LogsItAndKeepsRunning()
	{
		using var fixture = new TestHost(
			new LanguageServerClientHooks { TelemetryEvent = static _ => throw new InvalidOperationException("Host failure.") }
		);

		fixture.Target.TelemetryEvent(Parse("{}"));

		Assert.IsTrue(fixture.Logger.HasEntryAtLeast(LogLevel.Warning));
	}

	[TestMethod]
	public void TelemetryEvent_FromAStaleConnection_DoesNotReachTheHook()
	{
		int calls = 0;
		using var fixture = new TestHost(new LanguageServerClientHooks { TelemetryEvent = _ => calls++ });

		fixture.CloseGate();
		fixture.Target.TelemetryEvent(Parse("{}"));

		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public void ShowMessage_WithAHook_HandsTheMessageToTheHookInsteadOfTheLogger()
	{
		var received = new List<WindowMessageParams>();
		using var fixture = new TestHost(new LanguageServerClientHooks { ShowMessage = received.Add });

		fixture.Target.ShowMessage(new WindowMessageParams(MessageType.Warning, "from the server"));

		Assert.HasCount(1, received);
		Assert.AreEqual(new WindowMessageParams(MessageType.Warning, "from the server"), received[0]);
		Assert.IsEmpty(fixture.Logger.Logs);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("   ")]
	public void ShowMessage_WithAHookAndNoText_CallsNothing(string? message)
	{
		int calls = 0;
		using var fixture = new TestHost(new LanguageServerClientHooks { ShowMessage = _ => calls++ });

		fixture.Target.ShowMessage(new WindowMessageParams(MessageType.Error, message));

		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public void LogTrace_WithAHook_HandsTheTraceToTheHookInsteadOfTheLogger()
	{
		var received = new List<LogTraceParams>();
		using var fixture = new TestHost(new LanguageServerClientHooks { LogTrace = received.Add });

		fixture.Target.LogTrace(new LogTraceParams("Handled hover", "took 3 ms"));

		Assert.AreSequenceEqual([new LogTraceParams("Handled hover", "took 3 ms")], received);
		Assert.IsEmpty(fixture.Logger.Logs);
	}

	[TestMethod]
	public void LogTrace_WithoutAHook_LogsTheMessageAtDebug()
	{
		using var fixture = new TestHost();

		fixture.Target.LogTrace(new LogTraceParams("Handled hover", "took 3 ms"));

		Assert.Contains("Debug|[LS $/logTrace] Handled hover|", fixture.Logger.Logs);
	}

	[TestMethod]
	public void LogTrace_WhenTheHookThrows_LogsTheFailureAndThenTheTraceAsWithoutAHook()
	{
		using var fixture = new TestHost(new LanguageServerClientHooks { LogTrace = _ => throw new InvalidOperationException("hook fault") });

		fixture.Target.LogTrace(new LogTraceParams("Handled hover"));

		Assert.Contains("Debug|[LS $/logTrace] Handled hover|", fixture.Logger.Logs);

		Assert.Contains(
			static log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("hook fault", StringComparison.Ordinal),
			fixture.Logger.Logs
		);
	}

	[TestMethod]
	public void LogTrace_FromAStaleConnection_DropsTheTrace()
	{
		int calls = 0;
		using var fixture = new TestHost(new LanguageServerClientHooks { LogTrace = _ => calls++ });
		fixture.CloseGate();

		fixture.Target.LogTrace(new LogTraceParams("late"));

		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public void ShowMessage_FromAStaleConnection_DropsTheMessage()
	{
		int calls = 0;
		using var fixture = new TestHost(new LanguageServerClientHooks { ShowMessage = _ => calls++ });
		fixture.CloseGate();

		fixture.Target.ShowMessage(new WindowMessageParams(MessageType.Info, "late"));

		Assert.AreEqual(0, calls);

		Assert.Contains(
			static log => log.StartsWith("Debug|", StringComparison.Ordinal) && log.Contains("stale", StringComparison.Ordinal),
			fixture.Logger.Logs
		);
	}

	[TestMethod]
	public void ShowMessage_WhenTheHookThrows_LogsTheFailureAndThenTheMessageAsWithoutAHook()
	{
		using var fixture = new TestHost(new LanguageServerClientHooks { ShowMessage = _ => throw new InvalidOperationException("hook fault") });

		fixture.Target.ShowMessage(new WindowMessageParams(MessageType.Error, "boom"));

		Assert.Contains(
			static log =>
				log.StartsWith("Warn|", StringComparison.Ordinal)
				&& log.Contains("window/showMessage", StringComparison.Ordinal)
				&& log.Contains("hook fault", StringComparison.Ordinal),

			fixture.Logger.Logs
		);

		Assert.Contains("Error|[LS window/showMessage] boom|", fixture.Logger.Logs);
	}

	[TestMethod]
	public async Task ShowMessageRequestAsync_WithAHook_AnswersWithTheChosenAction()
	{
		ShowMessageRequestParams? received = null;

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ShowMessageRequestAsync = (parameters, _) =>
				{
					received = parameters;
					return Task.FromResult<MessageActionItemPayload?>(parameters.Actions![1]);
				},
			}
		);

		var request = new ShowMessageRequestParams(
			MessageType.Info,
			"Reload?",
			[new MessageActionItemPayload("Yes"), new MessageActionItemPayload("No")]
		);

		MessageActionItemPayload? answer = await fixture.Target.ShowMessageRequestAsync(request, CancellationToken.None);

		Assert.AreEqual(new MessageActionItemPayload("No"), answer);
		Assert.AreEqual("Reload?", received?.Message);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	public async Task ShowMessageRequestAsync_WithoutMessageText_AnswersNullWithoutReachingTheHook(string? message)
	{
		int calls = 0;

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ShowMessageRequestAsync = (_, _) =>
				{
					calls++;
					return Task.FromResult<MessageActionItemPayload?>(new MessageActionItemPayload("Yes"));
				},
			}
		);

		MessageActionItemPayload? answer = await fixture.Target.ShowMessageRequestAsync(
			new ShowMessageRequestParams(MessageType.Info, message, [new MessageActionItemPayload("Yes")]),
			CancellationToken.None
		);

		Assert.IsNull(answer);
		Assert.AreEqual(0, calls);
		Assert.IsFalse(fixture.Logger.HasEntryAtLeast(LogLevel.Warning));
	}

	[TestMethod]
	[DataRow("Maybe", DisplayName = "A title that names none of the actions")]
	[DataRow(null, DisplayName = "A choice without a title")]
	public async Task ShowMessageRequestAsync_WhenTheHookChoosesAnActionTheServerDidNotOffer_AnswersNull(string? title)
	{
		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ShowMessageRequestAsync = (_, _) => Task.FromResult<MessageActionItemPayload?>(new MessageActionItemPayload(title)),
			}
		);

		MessageActionItemPayload? answer = await fixture.Target.ShowMessageRequestAsync(
			new ShowMessageRequestParams(MessageType.Info, "Reload?", [new MessageActionItemPayload("Yes"), new MessageActionItemPayload("No")]),
			CancellationToken.None
		);

		Assert.IsNull(answer);

		Assert.Contains(
			static log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("did not offer", StringComparison.Ordinal),
			fixture.Logger.Logs
		);
	}

	[TestMethod]
	public async Task ShowMessageRequestAsync_WhenTheServerOfferedNoActions_AnswersNullForAnyChoice()
	{
		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ShowMessageRequestAsync = (_, _) => Task.FromResult<MessageActionItemPayload?>(new MessageActionItemPayload("Yes")),
			}
		);

		Assert.IsNull(
			await fixture.Target.ShowMessageRequestAsync(new ShowMessageRequestParams(MessageType.Info, "Reload?", null), CancellationToken.None)
		);
	}

	[TestMethod]
	public async Task ShowMessageRequestAsync_WithoutAHook_LogsTheMessageAndAnswersNull()
	{
		using var fixture = new TestHost();

		MessageActionItemPayload? answer = await fixture.Target.ShowMessageRequestAsync(
			new ShowMessageRequestParams(MessageType.Warning, "Reload?", [new MessageActionItemPayload("Yes")]),
			CancellationToken.None
		);

		Assert.IsNull(answer);
		Assert.Contains("Warn|[LS window/showMessageRequest] Reload?|", fixture.Logger.Logs);
	}

	[TestMethod]
	public async Task ShowMessageRequestAsync_WhenTheHookThrows_AnswersNull()
	{
		using var fixture = new TestHost(
			new LanguageServerClientHooks { ShowMessageRequestAsync = (_, _) => throw new InvalidOperationException("hook fault") }
		);

		MessageActionItemPayload? answer = await fixture.Target.ShowMessageRequestAsync(
			new ShowMessageRequestParams(MessageType.Warning, "Reload?", null),
			CancellationToken.None
		);

		Assert.IsNull(answer);

		Assert.Contains(
			static log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("hook fault", StringComparison.Ordinal),
			fixture.Logger.Logs
		);

		Assert.Contains("Warn|[LS window/showMessageRequest] Reload?|", fixture.Logger.Logs);
	}

	[TestMethod]
	public async Task ShowMessageRequestAsync_WhenTheServerCancelsTheRequest_CancelsTheTokenOfTheHook()
	{
		using var cancellation = new CancellationTokenSource();
		var reachedHook = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ShowMessageRequestAsync = async (_, token) =>
				{
					reachedHook.SetResult(true);
					await Task.Delay(Timeout.InfiniteTimeSpan, token);

					return null;
				},
			}
		);

		Task<MessageActionItemPayload?> pending = fixture.Target.ShowMessageRequestAsync(
			new ShowMessageRequestParams(MessageType.Info, "wait", null),
			cancellation.Token
		);

		await reachedHook.Task.WaitAsync(TestPolling.DefaultTimeout);
		await cancellation.CancelAsync();

		Assert.IsNull(await pending.WaitAsync(TestPolling.DefaultTimeout));
	}

	[TestMethod]
	public async Task ShowMessageRequestAsync_WhenTheSessionEnds_CancelsTheTokenOfTheHook()
	{
		var reachedHook = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ShowMessageRequestAsync = async (_, token) =>
				{
					reachedHook.SetResult(true);
					await Task.Delay(Timeout.InfiniteTimeSpan, token);

					return null;
				},
			}
		);

		Task<MessageActionItemPayload?> pending = fixture.Target.ShowMessageRequestAsync(
			new ShowMessageRequestParams(MessageType.Info, "wait", null),
			CancellationToken.None
		);

		await reachedHook.Task.WaitAsync(TestPolling.DefaultTimeout);
		await fixture.EndSessionAsync();

		Assert.IsNull(await pending.WaitAsync(TestPolling.DefaultTimeout));
	}

	[TestMethod]
	public async Task ShowDocumentAsync_WhenTheSessionEnds_CancelsTheTokenOfTheHookAndAnswersNoSuccess()
	{
		var reachedHook = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ShowDocumentAsync = async (_, token) =>
				{
					reachedHook.SetResult(true);
					await Task.Delay(Timeout.InfiniteTimeSpan, token);

					return true;
				},
			}
		);

		Task<ShowDocumentResponse> pending = fixture.Target.ShowDocumentAsync(
			new ShowDocumentParams(Uri: "file:///a.cs", External: false, TakeFocus: true, Selection: null),
			CancellationToken.None
		);

		await reachedHook.Task.WaitAsync(TestPolling.DefaultTimeout);
		await fixture.EndSessionAsync();

		Assert.IsFalse((await pending.WaitAsync(TestPolling.DefaultTimeout)).Success);
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_WhenTheSessionEnds_CancelsTheTokenOfTheHookAndReleasesTheGate()
	{
		var reachedHook = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		int calls = 0;

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ApplyWorkspaceEditAsync = async (_, token) =>
				{
					if (Interlocked.Increment(ref calls) > 1)
						return new ApplyWorkspaceEditResponse(Applied: true);

					reachedHook.SetResult(true);
					await Task.Delay(Timeout.InfiniteTimeSpan, token);

					return new ApplyWorkspaceEditResponse(Applied: true);
				},
			}
		);

		Task<ApplyWorkspaceEditResponse> pending = fixture.Target.ApplyWorkspaceEditAsync(s_edit, CancellationToken.None);

		await reachedHook.Task.WaitAsync(TestPolling.DefaultTimeout);

		// A request of the next session shares the gate that the hook of this session holds.
		var next = new ClientRpcTarget(
			context: fixture.Host.Context,
			serverMessageRouter: fixture.Host.Router,
			settingsSnapshotCache: fixture.Host.SettingsCache,
			messageOptions: LspSerialization.ForMessages(fixture.Logger),
			connectionGeneration: Generation
		);

		Task<ApplyWorkspaceEditResponse> queued = next.ApplyWorkspaceEditAsync(s_edit, CancellationToken.None);

		await fixture.EndSessionAsync();

		Assert.IsFalse((await pending.WaitAsync(TestPolling.DefaultTimeout)).Applied);
		Assert.IsTrue((await queued.WaitAsync(TestPolling.DefaultTimeout)).Applied);
	}

	[TestMethod]
	public void Progress_WithAHook_HandsTheWorkDoneReportToTheHook()
	{
		var received = new List<ProgressParams>();
		using var fixture = new TestHost(new LanguageServerClientHooks { Progress = received.Add });

		fixture.Target.Progress(
			Parse("""{ "token": "load-1", "value": { "kind": "begin", "title": "Loading", "message": "a.csproj", "percentage": 10 } }""")
		);

		fixture.Target.Progress(Parse("""{ "token": 7, "value": { "kind": "end" } }"""));

		Assert.HasCount(2, received);
		Assert.AreEqual("load-1", received[0].Token);
		Assert.AreEqual(new WorkDoneProgressPayload(Kind: "begin", Title: "Loading", Message: "a.csproj", Percentage: 10), received[0].Value);
		Assert.AreEqual("7", received[1].Token);
		Assert.AreEqual("end", received[1].Value.Kind);
	}

	[TestMethod]
	public void Progress_WithAReportThatNestsPastTheDefaultDepth_StillReachesTheHook()
	{
		var received = new List<ProgressParams>();
		using var fixture = new TestHost(new LanguageServerClientHooks { Progress = received.Add });

		// The client reads every server message with the message options, whose depth bound is 512, not the 64 of the default.
		string nested = new string('[', 100) + new string(']', 100);

		using var document = JsonDocument.Parse(
			$$"""{ "token": "deep", "value": { "kind": "begin", "title": "Loading", "extra": {{nested}} } }""",
			new JsonDocumentOptions { MaxDepth = 512 }
		);

		fixture.Target.Progress(document.RootElement);

		Assert.HasCount(1, received);
		Assert.AreEqual("Loading", received[0].Value.Title);
	}

	[TestMethod]
	public void Progress_WithAHookAndAValueThatIsNoReport_CallsNothing()
	{
		int calls = 0;
		using var fixture = new TestHost(new LanguageServerClientHooks { Progress = _ => calls++ });

		fixture.Target.Progress(Parse("""{ "token": "partial", "value": [1, 2, 3] }"""));
		fixture.Target.Progress(Parse("""{ "token": "x", "value": { "kind": "unknown" } }"""));
		fixture.Target.Progress(Parse("""{ "value": { "kind": "begin" } }"""));

		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public void Progress_ForATokenWithASubscriber_LeavesThePartialResultToTheConnection()
	{
		int hookCalls = 0;
		using var fixture = new TestHost(new LanguageServerClientHooks { Progress = _ => hookCalls++ });

		using IDisposable subscription = fixture.Host.Subscribers.PartialResults.Subscribe<JsonElement>("both", _ => { });

		fixture.Target.Progress(Parse("""{ "token": "both", "value": { "kind": "report" } }"""));

		Assert.AreEqual(0, hookCalls);
		Assert.IsEmpty(fixture.Logger.Logs);

		fixture.Target.Progress(Parse("""{ "token": "other", "value": { "kind": "report" } }"""));

		Assert.AreEqual(1, hookCalls);
	}

	[TestMethod]
	public void Progress_ForAnIntegerTokenThatTheSubscriberSpelledAsAString_LeavesThePartialResultToTheConnection()
	{
		int hookCalls = 0;
		using var fixture = new TestHost(new LanguageServerClientHooks { Progress = _ => hookCalls++ });

		using IDisposable subscription = fixture.Host.Subscribers.PartialResults.Subscribe<JsonElement>("17", _ => { });

		fixture.Target.Progress(Parse("""{ "token": 17, "value": { "kind": "report" } }"""));

		Assert.AreEqual(0, hookCalls);
	}

	[TestMethod]
	public void Progress_WithoutAHook_LogsTheNotificationAsIgnored()
	{
		using var fixture = new TestHost();

		fixture.Target.Progress(Parse("""{ "token": "x", "value": { "kind": "begin" } }"""));

		Assert.Contains(
			static log => log.StartsWith("Debug|", StringComparison.Ordinal) && log.Contains("$/progress", StringComparison.Ordinal),
			fixture.Logger.Logs
		);
	}

	[TestMethod]
	public void CreateWorkDoneProgress_WithAProgressHook_AcknowledgesWithoutLogging()
	{
		using var fixture = new TestHost(new LanguageServerClientHooks { Progress = static _ => { } });

		Assert.IsNull(fixture.Target.CreateWorkDoneProgress(Parse("""{ "token": "x" }""")));
		Assert.IsEmpty(fixture.Logger.Logs);
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_WithAHook_AnswersWithTheResponseOfTheHook()
	{
		ApplyWorkspaceEditParams? received = null;

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ApplyWorkspaceEditAsync = (parameters, _) =>
				{
					received = parameters;
					return Task.FromResult(new ApplyWorkspaceEditResponse(Applied: true));
				},
			}
		);

		ApplyWorkspaceEditResponse response = await fixture.Target.ApplyWorkspaceEditAsync(s_edit, CancellationToken.None);

		Assert.IsTrue(response.Applied);
		Assert.AreEqual("Fix", received?.Label);
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_WithoutAHook_AnswersThatNothingWasApplied()
	{
		using var fixture = new TestHost();

		ApplyWorkspaceEditResponse response = await fixture.Target.ApplyWorkspaceEditAsync(s_edit, CancellationToken.None);

		Assert.IsFalse(response.Applied);
		Assert.IsFalse(string.IsNullOrWhiteSpace(response.FailureReason));
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_WhenTheHookThrows_LogsItAndAnswersAsWithoutAHook()
	{
		using var withoutHook = new TestHost();
		ApplyWorkspaceEditResponse unsetAnswer = await withoutHook.Target.ApplyWorkspaceEditAsync(s_edit, CancellationToken.None);

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ApplyWorkspaceEditAsync = (_, _) => throw new InvalidOperationException(@"view is busy at C:\Users\someone\secret.lua"),
			}
		);

		ApplyWorkspaceEditResponse response = await fixture.Target.ApplyWorkspaceEditAsync(s_edit, CancellationToken.None);

		Assert.AreEqual(unsetAnswer, response);
		Assert.DoesNotContain("secret.lua", response.FailureReason ?? string.Empty);

		Assert.Contains(
			static log =>
				log.StartsWith("Warn|", StringComparison.Ordinal)
				&& log.Contains("workspace/applyEdit", StringComparison.Ordinal)
				&& log.Contains("secret.lua", StringComparison.Ordinal),

			fixture.Logger.Logs
		);
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_FromAStaleConnection_DoesNotCallTheHook()
	{
		int calls = 0;

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ApplyWorkspaceEditAsync = (_, _) =>
				{
					calls++;
					return Task.FromResult(new ApplyWorkspaceEditResponse(Applied: true));
				},
			}
		);

		fixture.CloseGate();

		ApplyWorkspaceEditResponse response = await fixture.Target.ApplyWorkspaceEditAsync(s_edit, CancellationToken.None);

		Assert.IsFalse(response.Applied);
		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_WhenTheConnectionEndsWhileTheRequestWaitsAtTheGate_DoesNotCallTheHook()
	{
		var firstEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int calls = 0;

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ApplyWorkspaceEditAsync = async (_, _) =>
				{
					if (Interlocked.Increment(ref calls) == 1)
					{
						firstEntered.SetResult(true);
						await releaseFirst.Task.ConfigureAwait(false);
					}

					return new ApplyWorkspaceEditResponse(Applied: true);
				},
			}
		);

		Task<ApplyWorkspaceEditResponse> first = fixture.Target.ApplyWorkspaceEditAsync(s_edit, CancellationToken.None);
		await firstEntered.Task.WaitAsync(TestPolling.DefaultTimeout);

		Task<ApplyWorkspaceEditResponse> second = fixture.Target.ApplyWorkspaceEditAsync(s_edit, CancellationToken.None);

		// The second request passed its first check and waits at the gate; its connection ends before the first hook returns.
		await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.CancellationToken);

		Assert.IsFalse(second.IsCompleted);

		fixture.CloseGate();
		releaseFirst.SetResult(true);

		Assert.IsTrue((await first.WaitAsync(TestPolling.DefaultTimeout)).Applied);

		ApplyWorkspaceEditResponse stale = await second.WaitAsync(TestPolling.DefaultTimeout);

		Assert.IsFalse(stale.Applied);
		Assert.Contains("ended", stale.FailureReason ?? string.Empty);
		Assert.AreEqual(1, Volatile.Read(ref calls));
	}

	[TestMethod]
	public void Progress_WhenTheHookThrows_LogsTheFailureAndDropsTheReport()
	{
		using var fixture = new TestHost(new LanguageServerClientHooks { Progress = _ => throw new InvalidOperationException("hook fault") });

		fixture.Target.Progress(Parse("""{ "token": "x", "value": { "kind": "begin" } }"""));

		Assert.Contains(
			static log =>
				log.StartsWith("Warn|", StringComparison.Ordinal)
				&& log.Contains("$/progress", StringComparison.Ordinal)
				&& log.Contains("hook fault", StringComparison.Ordinal),

			fixture.Logger.Logs
		);
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_WithTwoOverlappingRequests_RunsTheHookOneAtATimeInArrivalOrder()
	{
		var started = new List<string>();
		var finished = new List<string>();
		var firstEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int running = 0;
		int mostRunningAtOnce = 0;

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ApplyWorkspaceEditAsync = async (parameters, _) =>
				{
					int now = Interlocked.Increment(ref running);

					lock (started)
					{
						started.Add(parameters.Label ?? string.Empty);
						mostRunningAtOnce = Math.Max(mostRunningAtOnce, now);
					}

					if (parameters.Label == "first")
					{
						firstEntered.SetResult(true);
						await releaseFirst.Task.ConfigureAwait(false);
					}

					lock (started)
						finished.Add(parameters.Label ?? string.Empty);

					Interlocked.Decrement(ref running);
					return new ApplyWorkspaceEditResponse(Applied: true);
				},
			}
		);

		Task<ApplyWorkspaceEditResponse> first = fixture.Target.ApplyWorkspaceEditAsync(s_edit with { Label = "first" }, CancellationToken.None);

		await firstEntered.Task.WaitAsync(TestPolling.DefaultTimeout);

		Task<ApplyWorkspaceEditResponse> second = fixture.Target.ApplyWorkspaceEditAsync(s_edit with { Label = "second" }, CancellationToken.None);

		// The second request waits at the gate while the first is still applying.
		await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.CancellationToken);

		Assert.IsFalse(second.IsCompleted);
		Assert.AreSequenceEqual(["first"], started);

		releaseFirst.SetResult(true);

		Assert.IsTrue((await first.WaitAsync(TestPolling.DefaultTimeout)).Applied);
		Assert.IsTrue((await second.WaitAsync(TestPolling.DefaultTimeout)).Applied);

		Assert.AreSequenceEqual(["first", "second"], started);
		Assert.AreSequenceEqual(["first", "second"], finished);
		Assert.AreEqual(1, mostRunningAtOnce);
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_WhileAnEarlierRequestIsApplying_CancelsTheWaitWithTheTokenOfTheRequest()
	{
		var firstEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int calls = 0;

		using var fixture = new TestHost(
			new LanguageServerClientHooks
			{
				ApplyWorkspaceEditAsync = async (_, _) =>
				{
					if (Interlocked.Increment(ref calls) == 1)
					{
						firstEntered.SetResult(true);
						await releaseFirst.Task.ConfigureAwait(false);
					}

					return new ApplyWorkspaceEditResponse(Applied: true);
				},
			}
		);

		Task<ApplyWorkspaceEditResponse> first = fixture.Target.ApplyWorkspaceEditAsync(s_edit, CancellationToken.None);
		await firstEntered.Task.WaitAsync(TestPolling.DefaultTimeout);

		using var cancellation = new CancellationTokenSource();
		Task<ApplyWorkspaceEditResponse> second = fixture.Target.ApplyWorkspaceEditAsync(s_edit, cancellation.Token);

		await cancellation.CancelAsync();

		ApplyWorkspaceEditResponse canceled = await second.WaitAsync(TestPolling.DefaultTimeout);

		Assert.IsFalse(canceled.Applied);
		Assert.AreEqual(1, Volatile.Read(ref calls));

		releaseFirst.SetResult(true);

		Assert.IsTrue((await first.WaitAsync(TestPolling.DefaultTimeout)).Applied);
	}
}
