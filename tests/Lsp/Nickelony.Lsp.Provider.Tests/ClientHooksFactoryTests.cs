using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Lsp.Protocol;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class ClientHooksFactoryTests
{
	private static LanguageServerClientHooks Create(
		LanguageServerFeatureProviderHooks hooks,
		ILogger? logger = null,
		ServerPositionMapper? positions = null
	)
	{
		return ClientHooksFactory.Create(hooks, identityPolicy: TestPaths.IdentityPolicy, logger: logger ?? NullLogger.Instance, positions: positions);
	}

	[TestMethod]
	public void Create_LeavesEveryClientHookUnsetForAnUnsetHostHook()
	{
		LanguageServerClientHooks hooks = Create(new LanguageServerFeatureProviderHooks());

		Assert.IsNull(hooks.ShowMessage);
		Assert.IsNull(hooks.ShowMessageRequestAsync);
		Assert.IsNull(hooks.LogTrace);
		Assert.IsNull(hooks.Progress);
		Assert.IsNull(hooks.ApplyWorkspaceEditAsync);
		Assert.IsNull(hooks.ShowDocumentAsync);
		Assert.IsNull(hooks.TelemetryEvent);
		Assert.IsNull(hooks.ServerMessageHandlers);
	}

	[TestMethod]
	public async Task ShowDocumentAsync_HandsTheDocumentTheFlagsAndTheSelectionToTheHost()
	{
		ShowDocumentRequest? received = null;
		string uri = DocumentUri.FromLocalPath(TestPaths.Script("a.cs")).ToString();

		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks
			{
				ShowDocumentAsync = (request, _) =>
				{
					received = request;
					return Task.FromResult(true);
				},
			}
		);

		var selection = new RangePayload(new PositionPayload(1, 2), new PositionPayload(1, 5));

		bool shown = await hooks.ShowDocumentAsync!(new ShowDocumentParams(uri, External: false, TakeFocus: true, selection), CancellationToken.None);

		Assert.IsTrue(shown);
		Assert.AreEqual(uri, received!.Uri);
		Assert.AreEqual(TestPaths.Script("a.cs"), received.DocumentUri!.LocalPath);
		Assert.IsFalse(received.IsExternal);
		Assert.IsTrue(received.TakeFocus);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 2), new TextPosition(1, 5)), received.Selection);
	}

	[TestMethod]
	public async Task ShowDocumentAsync_ForAServerThatCountsLinesDifferently_HandsTheSelectionInTheLinesOfTheHost()
	{
		ShowDocumentRequest? received = null;

		string path = TestPaths.Script("a.cs");
		string uri = DocumentUri.FromLocalPath(path).ToString();

		// The server ends the first line at the line separator, so the text has two lines for the host and three for the server.
		string text = "// note" + (char)0x2028 + "int a;\r\nint b;";

		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks
			{
				ShowDocumentAsync = (request, _) =>
				{
					received = request;
					return Task.FromResult(true);
				},
			},

			positions: new ServerPositionMapper(LineTerminatorMode.Unicode, documentUri => documentUri.LocalPath == path ? text : null)
		);

		var selection = new RangePayload(new PositionPayload(1, 4), new PositionPayload(2, 5));

		await hooks.ShowDocumentAsync!(new ShowDocumentParams(uri, External: false, TakeFocus: true, selection), CancellationToken.None);

		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 12), new TextPosition(1, 5)), received!.Selection);
	}

	[TestMethod]
	public async Task ShowDocumentAsync_ForADocumentTheProviderHoldsNoTextOf_HandsTheSelectionAsTheServerSentIt()
	{
		ShowDocumentRequest? received = null;
		string uri = DocumentUri.FromLocalPath(TestPaths.Script("a.cs")).ToString();

		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks
			{
				ShowDocumentAsync = (request, _) =>
				{
					received = request;
					return Task.FromResult(true);
				},
			},

			positions: new ServerPositionMapper(LineTerminatorMode.Unicode, static _ => null)
		);

		var selection = new RangePayload(new PositionPayload(1, 4), new PositionPayload(2, 5));

		await hooks.ShowDocumentAsync!(new ShowDocumentParams(uri, External: false, TakeFocus: true, selection), CancellationToken.None);

		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 4), new TextPosition(2, 5)), received!.Selection);
	}

	[TestMethod]
	public async Task ShowDocumentAsync_ForAnAddressThatIsNoDocument_PassesTheRawUriAndNoDocument()
	{
		ShowDocumentRequest? received = null;

		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks
			{
				ShowDocumentAsync = (request, _) =>
				{
					received = request;
					return Task.FromResult(true);
				},
			}
		);

		await hooks.ShowDocumentAsync!(
			new ShowDocumentParams(Uri: "https://example.com/docs", External: true, TakeFocus: null, Selection: null),
			CancellationToken.None
		);

		Assert.IsTrue(received!.IsExternal);
		Assert.IsFalse(received.TakeFocus);
		Assert.IsNull(received.Selection);
		Assert.AreEqual("https://example.com/docs", received.Uri);
	}

	[TestMethod]
	public async Task ShowDocumentAsync_WithoutAUri_AnswersNotShownWithoutReachingTheHost()
	{
		int calls = 0;

		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks
			{
				ShowDocumentAsync = (_, _) =>
				{
					calls++;
					return Task.FromResult(true);
				},
			}
		);

		Assert.IsFalse(
			await hooks.ShowDocumentAsync!(new ShowDocumentParams(Uri: " ", External: null, TakeFocus: null, Selection: null), CancellationToken.None)
		);

		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public void TelemetryEvent_PassesTheHostHookThrough()
	{
		Action<System.Text.Json.JsonElement> hook = static _ => { };
		Assert.AreSame(hook, Create(new LanguageServerFeatureProviderHooks { TelemetryEvent = hook }).TelemetryEvent);
	}

	[TestMethod]
	public void ServerMessageHandlers_PassesTheHostHandlersThrough()
	{
		var handlers = new Dictionary<string, Func<System.Text.Json.JsonElement, CancellationToken, Task<System.Text.Json.JsonElement?>>>
		{
			["razor/provideDynamicFileInfo"] = static (_, _) => Task.FromResult<System.Text.Json.JsonElement?>(null),
		};

		LanguageServerClientHooks hooks = Create(new LanguageServerFeatureProviderHooks { ServerMessageHandlers = handlers });

		Assert.AreSame(handlers["razor/provideDynamicFileInfo"], Assert.ContainsSingle(hooks.ServerMessageHandlers!).Value);
	}

	[TestMethod]
	public void Create_SetsOnlyTheClientHooksOfTheHostHooksThatAreSet()
	{
		LanguageServerClientHooks hooks = Create(new LanguageServerFeatureProviderHooks { Progress = static _ => { } });

		Assert.IsNull(hooks.ShowMessage);
		Assert.IsNull(hooks.ShowMessageRequestAsync);
		Assert.IsNotNull(hooks.Progress);
		Assert.IsNull(hooks.ApplyWorkspaceEditAsync);
	}

	[TestMethod]
	[DataRow(MessageType.Error, WindowMessageKind.Error)]
	[DataRow(MessageType.Warning, WindowMessageKind.Warning)]
	[DataRow(MessageType.Info, WindowMessageKind.Information)]
	[DataRow(MessageType.Log, WindowMessageKind.Log)]
	[DataRow(MessageType.Debug, WindowMessageKind.Debug)]
	[DataRow((MessageType)99, WindowMessageKind.Log)]
	public void ShowMessage_HandsTheKindAndTheTextToTheHostHook(MessageType type, WindowMessageKind expectedKind)
	{
		var received = new List<WindowMessage>();
		LanguageServerClientHooks hooks = Create(new LanguageServerFeatureProviderHooks { ShowMessage = received.Add });

		hooks.ShowMessage!(new WindowMessageParams(type, "Loading projects"));

		Assert.HasCount(1, received);
		Assert.AreEqual(expectedKind, received[0].Kind);
		Assert.AreEqual("Loading projects", received[0].Text);
		Assert.IsEmpty(received[0].Actions);
	}

	[TestMethod]
	public void ShowMessage_WithoutAType_ReadsAsALog()
	{
		var received = new List<WindowMessage>();
		LanguageServerClientHooks hooks = Create(new LanguageServerFeatureProviderHooks { ShowMessage = received.Add });

		hooks.ShowMessage!(new WindowMessageParams(Type: null, "x"));

		Assert.AreEqual(WindowMessageKind.Log, received[0].Kind);
	}

	[TestMethod]
	public async Task ShowMessageRequestAsync_HandsTheMessageWithItsActionsToTheHostAndAnswersTheChosenOne()
	{
		WindowMessage? received = null;

		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks
			{
				ShowMessageRequestAsync = (message, _) =>
				{
					received = message;
					return Task.FromResult<string?>("No");
				},
			}
		);

		MessageActionItemPayload? answer = await hooks.ShowMessageRequestAsync!(
			new ShowMessageRequestParams(MessageType.Info, "Reload?", [new MessageActionItemPayload("Yes"), new MessageActionItemPayload("No")]),
			CancellationToken.None
		);

		Assert.AreEqual(new MessageActionItemPayload("No"), answer);
		Assert.AreEqual(WindowMessageKind.Information, received?.Kind);
		Assert.AreSequenceEqual(["Yes", "No"], received?.Actions);
	}

	[TestMethod]
	public async Task ShowMessageRequestAsync_OffersNoActionWithoutATitle()
	{
		WindowMessage? received = null;

		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks
			{
				ShowMessageRequestAsync = (message, _) =>
				{
					received = message;
					return Task.FromResult<string?>(null);
				},
			}
		);

		_ = await hooks.ShowMessageRequestAsync!(
			new ShowMessageRequestParams(
				MessageType.Info,
				"Reload?",
				[new MessageActionItemPayload("Yes"), new MessageActionItemPayload(null), new MessageActionItemPayload(" "), new MessageActionItemPayload("No")]
			),

			CancellationToken.None
		);

		Assert.AreSequenceEqual(["Yes", "No"], received?.Actions);
	}

	[TestMethod]
	public async Task ShowMessageRequestAsync_AnswersNullWhenTheHostChoosesNothing()
	{
		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks { ShowMessageRequestAsync = static (_, _) => Task.FromResult<string?>(null) }
		);

		MessageActionItemPayload? answer = await hooks.ShowMessageRequestAsync!(
			new ShowMessageRequestParams(MessageType.Info, "Reload?", [new MessageActionItemPayload("Yes")]),
			CancellationToken.None
		);

		Assert.IsNull(answer);
	}

	[TestMethod]
	[DataRow("begin", WorkDoneProgressKind.Begin)]
	[DataRow("report", WorkDoneProgressKind.Report)]
	[DataRow("end", WorkDoneProgressKind.End)]
	public void Progress_HandsTheReportToTheHostHook(string kind, WorkDoneProgressKind expectedKind)
	{
		var received = new List<WorkDoneProgress>();
		LanguageServerClientHooks hooks = Create(new LanguageServerFeatureProviderHooks { Progress = received.Add });

		hooks.Progress!(new ProgressParams("load", new WorkDoneProgressPayload(kind, Title: "Loading", Message: "a.csproj", Percentage: 40)));

		Assert.HasCount(1, received);
		Assert.AreEqual(new WorkDoneProgress(Token: "load", Kind: expectedKind, Title: "Loading", Message: "a.csproj", Percentage: 40), received[0]);
	}

	[TestMethod]
	public void LogTrace_HandsTheMessageAndItsDetailsToTheHostHook()
	{
		var received = new List<ServerTraceMessage>();
		LanguageServerClientHooks hooks = Create(new LanguageServerFeatureProviderHooks { LogTrace = received.Add });

		hooks.LogTrace!(new LogTraceParams("Received request 'initialize'", Verbose: "{}"));
		hooks.LogTrace!(new LogTraceParams("Sent response"));

		Assert.HasCount(2, received);
		Assert.AreEqual(new ServerTraceMessage("Received request 'initialize'", Details: "{}"), received[0]);
		Assert.AreEqual(new ServerTraceMessage("Sent response"), received[1]);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("  ")]
	public void LogTrace_WithoutAMessage_DoesNotReachTheHostHook(string? message)
	{
		var received = new List<ServerTraceMessage>();
		LanguageServerClientHooks hooks = Create(new LanguageServerFeatureProviderHooks { LogTrace = received.Add });

		hooks.LogTrace!(new LogTraceParams(message, Verbose: "details"));

		Assert.IsEmpty(received);
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_HandsTheEditToTheHostAsASharedModelAndAnswersItsOutcome()
	{
		string path = TestPaths.Script("a.test");
		WorkspaceEdit? received = null;

		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks
			{
				ApplyWorkspaceEditAsync = (edit, _) =>
				{
					received = edit;
					return Task.FromResult(true);
				},
			}
		);

		ApplyWorkspaceEditResponse response = await hooks.ApplyWorkspaceEditAsync!(
			new ApplyWorkspaceEditParams(
				"Fix",

				new WorkspaceEditPayload(
					changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
					{
						[new Uri(path).AbsoluteUri] =
						[
							new TextEditPayload(new RangePayload(new PositionPayload(2, 1), new PositionPayload(2, 4)), "x"),
						],
					},

					documentChanges: null
				)
			),

			CancellationToken.None
		);

		Assert.IsTrue(response.Applied);
		Assert.IsNull(response.FailureReason);
		Assert.IsNotNull(received);
		Assert.AreEqual(TestDocumentUris.Of(path).ToString(), received.DocumentEdits[0].DocumentUri.ToString());
		Assert.AreEqual(new TextPositionRange(new TextPosition(2, 1), new TextPosition(2, 4)), received.DocumentEdits[0].TextEdits[0].Range);
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_WithAFileOperation_ReachesTheHostOnlyWhenTheHostAppliesResourceOperations()
	{
		string created = Path.Combine(Path.GetTempPath(), "hooks-created.lua");
		string moved = Path.Combine(Path.GetTempPath(), "hooks-moved.lua");

		var parameters = new ApplyWorkspaceEditParams(
			Label: null,

			new WorkspaceEditPayload(
				changes: null,

				documentChanges:
				[
					new WorkspaceDocumentChangePayload(
						textDocument: null,
						edits: null,
						kind: "create",
						uri: FileUriConversion.FromPath(created),
						oldUri: null,
						newUri: null
					),

					new WorkspaceDocumentChangePayload(
						textDocument: null,
						edits: null,
						kind: "rename",
						uri: null,
						oldUri: FileUriConversion.FromPath(created),
						newUri: FileUriConversion.FromPath(moved)
					),
				]
			)
		);

		var received = new List<WorkspaceEdit>();

		LanguageServerFeatureProviderHooks hooks = new()
		{
			ApplyWorkspaceEditAsync = (edit, _) =>
			{
				received.Add(edit);
				return Task.FromResult(true);
			},
		};

		ApplyWorkspaceEditResponse refused = await ClientHooksFactory
			.Create(hooks, TestPaths.IdentityPolicy, NullLogger.Instance)
			.ApplyWorkspaceEditAsync!(parameters, CancellationToken.None);

		Assert.IsFalse(refused.Applied);
		Assert.IsEmpty(received);

		ApplyWorkspaceEditResponse accepted = await ClientHooksFactory
			.Create(hooks, identityPolicy: TestPaths.IdentityPolicy, logger: NullLogger.Instance, allowsResourceOperations: true)
			.ApplyWorkspaceEditAsync!(parameters, CancellationToken.None);

		Assert.IsTrue(accepted.Applied);

		WorkspaceEdit edit = Assert.ContainsSingle(received);

		Assert.IsInstanceOfType<CreateFile>(edit.Changes[0]);
		Assert.IsInstanceOfType<RenameFile>(edit.Changes[1]);
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_ForADocumentThatIsNoFile_ReachesTheHostOnlyWhileTheProviderTracksIt()
	{
		var received = new List<WorkspaceEdit>();
		bool tracked = false;

		LanguageServerClientHooks hooks = ClientHooksFactory.Create(
			hooks: new LanguageServerFeatureProviderHooks
			{
				ApplyWorkspaceEditAsync = (edit, _) =>
				{
					received.Add(edit);
					return Task.FromResult(true);
				},
			},

			identityPolicy: TestPaths.IdentityPolicy,
			logger: NullLogger.Instance,
			isTracked: documentUri => tracked && documentUri.ToString() == "untitled:Untitled-1"
		);

		var parameters = new ApplyWorkspaceEditParams(
			Label: null,

			new WorkspaceEditPayload(
				changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
				{
					["untitled:Untitled-1"] = [new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)), "x")],
				},

				documentChanges: null
			)
		);

		ApplyWorkspaceEditResponse untracked = await hooks.ApplyWorkspaceEditAsync!(parameters, CancellationToken.None);

		Assert.IsFalse(untracked.Applied);
		Assert.IsEmpty(received);

		tracked = true;

		ApplyWorkspaceEditResponse trackedResponse = await hooks.ApplyWorkspaceEditAsync(parameters, CancellationToken.None);

		Assert.IsTrue(trackedResponse.Applied);
		Assert.AreEqual("untitled:Untitled-1", Assert.ContainsSingle(received).DocumentEdits[0].DocumentUri.ToString());
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_WhenTheHostDoesNotApplyTheEdit_AnswersNotApplied()
	{
		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks { ApplyWorkspaceEditAsync = static (_, _) => Task.FromResult(false) }
		);

		ApplyWorkspaceEditResponse response = await hooks.ApplyWorkspaceEditAsync!(
			new ApplyWorkspaceEditParams(
				Label: null,

				new WorkspaceEditPayload(
					changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
					{
						[new Uri(TestPaths.Script("a.test")).AbsoluteUri] =
						[
							new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)), "x"),
						],
					},

					documentChanges: null
				)
			),

			CancellationToken.None
		);

		Assert.IsFalse(response.Applied);
		Assert.IsFalse(string.IsNullOrWhiteSpace(response.FailureReason));
	}

	[TestMethod]
	public async Task ApplyWorkspaceEditAsync_ForAnEditTheSharedModelCannotRepresent_AnswersNotAppliedWithoutCallingTheHost()
	{
		int calls = 0;

		LanguageServerClientHooks hooks = Create(
			new LanguageServerFeatureProviderHooks
			{
				ApplyWorkspaceEditAsync = (_, _) =>
				{
					calls++;
					return Task.FromResult(true);
				},
			}
		);

		WorkspaceEditPayload rename = PayloadTestHelpers
			.DeserializeCodeActionResponse(
				new object[]
				{
					new
					{
						title = "Rename file",

						edit = new
						{
							documentChanges = new object[]
							{
								new
								{
									kind = "rename",
									oldUri = new Uri(TestPaths.Script("a.test")).AbsoluteUri,
									newUri = new Uri(TestPaths.Script("b.test")).AbsoluteUri,
								},
							},
						},
					},
				}
			)!
			.Actions[0]
			.Edit!.Value;

		ApplyWorkspaceEditResponse response = await hooks.ApplyWorkspaceEditAsync!(
			new ApplyWorkspaceEditParams(Label: null, rename),
			CancellationToken.None
		);

		Assert.IsFalse(response.Applied);
		Assert.AreEqual(0, calls);
	}
}
