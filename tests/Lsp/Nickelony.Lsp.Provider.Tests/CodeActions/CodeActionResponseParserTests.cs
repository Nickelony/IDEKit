using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nickelony.Lsp.Protocol;
using static Nickelony.Lsp.Provider.Tests.PayloadTestHelpers;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class CodeActionResponseParserTests
{
	private static IReadOnlyList<CodeAction> Parse(CodeActionResponse? response, NegotiatedServerCapabilities? capabilities = null)
	{
		return CodeActionResponseParser.Parse(
			response,
			request: new CodeActionRequest(TestDocumentUris.Of(TestPaths.Script("test.lua")), "local a = 1", new TextRange(0, 0)),
			connectionGeneration: 1,
			capabilities: capabilities ?? NegotiatedServerCapabilities.None,
			identityPolicy: TestPaths.IdentityPolicy
		);
	}

	[TestMethod]
	public void Parse_AnEditThatStatesAVersion_CarriesTheHostVersionOfThatText()
	{
		string targetPath = TestPaths.Script("test.lua");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath: targetPath, content: "local a = 1", leases: DocumentLeaseKinds.Open, hostVersion: 21);

		IReadOnlyList<CodeAction> actions = CodeActionResponseParser.Parse(
			response: DeserializeCodeActionResponse(
				new object[]
				{
					new
					{
						title = "Swap parameters",

						edit = new
						{
							documentChanges = new object[]
							{
								new
								{
									textDocument = new { uri = new Uri(targetPath).AbsoluteUri, version = 1 },

									edits = new object[]
									{
										new
										{
											range = new { start = new { line = 0, character = 6 }, end = new { line = 0, character = 7 } },
											newText = "b",
										},
									},
								},
							},
						},
					},
				}
			),

			request: new CodeActionRequest(TestDocumentUris.Of(targetPath), "local a = 1", new TextRange(0, 0)),
			connectionGeneration: 1,
			capabilities: NegotiatedServerCapabilities.None,
			identityPolicy: TestPaths.IdentityPolicy,
			targets: new EditTargetPolicy(IsTracked: null, Positions: null, HostVersionOf: tracker.GetHostVersion)
		);

		Assert.AreEqual(21L, Assert.ContainsSingle(Assert.ContainsSingle(actions).Edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public void Parse_MapsEditActionsToTitlesKindsAndWorkspaceEdits()
	{
		string targetPath = TestPaths.Script("test.lua");

		IReadOnlyList<CodeAction> actions = Parse(
			DeserializeCodeActionResponse(
				new object[]
				{
					new
					{
						title = "Add semicolon",
						kind = "quickfix",
						isPreferred = true,

						edit = new
						{
							changes = new Dictionary<string, object[]>
							{
								[new Uri(targetPath).AbsoluteUri] =
								[
									new
									{
										range = new { start = new { line = 4, character = 0 }, end = new { line = 4, character = 0 } },
										newText = ";",
									},
								],
							},
						},
					},

					new
					{
						title = "Swap parameters",
						kind = "refactor.rewrite",

						edit = new
						{
							documentChanges = new object[]
							{
								new
								{
									textDocument = new { uri = new Uri(targetPath).AbsoluteUri },

									edits = new object[]
									{
										new
										{
											range = new { start = new { line = 1, character = 10 }, end = new { line = 1, character = 14 } },
											newText = "second",
										},
									},
								},
							},
						},
					},
				}
			)
		);

		Assert.HasCount(2, actions);

		CodeAction quickFix = actions[0];

		Assert.AreEqual("Add semicolon", quickFix.Title);
		Assert.AreEqual("quickfix", quickFix.Kind);
		Assert.IsTrue(quickFix.IsPreferred);
		Assert.IsNotNull(quickFix.Edit);
		Assert.HasCount(1, quickFix.Edit.DocumentEdits);
		Assert.AreEqual(TestDocumentUris.Of(targetPath).ToString(), quickFix.Edit.DocumentEdits[0].DocumentUri.ToString());
		Assert.AreEqual(new TextPositionRange(new TextPosition(4, 0), new TextPosition(4, 0)), quickFix.Edit.DocumentEdits[0].TextEdits[0].Range);
		Assert.AreEqual(";", quickFix.Edit.DocumentEdits[0].TextEdits[0].NewText);

		CodeAction refactor = actions[1];

		Assert.AreEqual("Swap parameters", refactor.Title);
		Assert.AreEqual("refactor.rewrite", refactor.Kind);
		Assert.IsFalse(refactor.IsPreferred);
		Assert.IsNotNull(refactor.Edit);
		Assert.AreEqual("second", refactor.Edit.DocumentEdits[0].TextEdits[0].NewText);
	}

	[TestMethod]
	public void Parse_UnrepresentableEdits_DropOnlyThatAction()
	{
		string targetPath = TestPaths.Script("test.lua");
		string otherPath = TestPaths.Script("other.lua");

		IReadOnlyList<CodeAction> actions = Parse(
			DeserializeCodeActionResponse(
				new object[]
				{
					new
					{
						title = "Rename file",
						kind = "quickfix",

						edit = new
						{
							documentChanges = new object[]
							{
								new
								{
									kind = "rename",
									oldUri = new Uri(targetPath).AbsoluteUri,
									newUri = new Uri(otherPath).AbsoluteUri,
								},
							},
						},
					},

					new
					{
						title = "Unresolvable target",
						kind = "quickfix",

						edit = new
						{
							changes = new Dictionary<string, object[]>
							{
								["https://example.com/not-a-file.lua"] =
								[
									new
									{
										range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 1 } },
										newText = "x",
									},
								],
							},
						},
					},

					new
					{
						title = "Usable",
						kind = "quickfix",

						edit = new
						{
							changes = new Dictionary<string, object[]>
							{
								[new Uri(targetPath).AbsoluteUri] =
								[
									new
									{
										range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 1 } },
										newText = "x",
									},
								],
							},
						},
					},
				}
			)
		);

		// One action's unrepresentable edit drops that action only; the independent usable action stays.
		Assert.HasCount(1, actions);
		Assert.AreEqual("Usable", actions[0].Title);
	}

	[TestMethod]
	public void Parse_UnusablePayloads_AreSkipped()
	{
		var response = new CodeActionResponse([
			new CodeActionPayload { Title = "noEdit", Kind = "quickfix" },

			new CodeActionPayload
			{
				Title = "   ",
				Kind = "quickfix",

				Edit = new WorkspaceEditPayload(
					changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
					{
						[new Uri(TestPaths.Script("test.lua")).AbsoluteUri] =
						[
							new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)), "x"),
						],
					},

					documentChanges: null
				),
			},
		]);

		IReadOnlyList<CodeAction> actions = Parse(response);

		Assert.IsEmpty(actions);
	}

	[TestMethod]
	public void Parse_NullOrEmptyResponse_ReturnsEmptyList()
	{
		Assert.IsEmpty(Parse(null));
		Assert.IsEmpty(Parse(new CodeActionResponse([])));
	}

	private static readonly NegotiatedServerCapabilities s_resolvingServer = new()
	{
		SupportsCodeActionResolve = true,
		ExecuteCommandNames = ["lua.setConfig"],
	};

	private static JsonElement Element(string json)
	{
		using var document = JsonDocument.Parse(json);
		return document.RootElement.Clone();
	}

	[TestMethod]
	public void Parse_ActionWithResolveData_IsKeptOnlyForAServerThatResolves()
	{
		var response = new CodeActionResponse([new CodeActionPayload { Title = "Add using", Data = Element("""{ "id": 1 }""") }]);

		Assert.IsEmpty(Parse(response));
		Assert.IsEmpty(Parse(response, new NegotiatedServerCapabilities { ExecuteCommandNames = ["lua.setConfig"] }));
		Assert.AreEqual("Add using", Parse(response, s_resolvingServer)[0].Title);
	}

	[TestMethod]
	public void Parse_EveryAction_CarriesTheOfferThatNamesTheRequestedDocument()
	{
		var response = new CodeActionResponse([new CodeActionPayload { Title = "Add using", Data = Element("""{ "id": 1 }""") }]);

		CodeAction action = Parse(response, s_resolvingServer)[0];

		var offer = (CodeActionOffer)action.Data!;

		Assert.AreEqual(TestDocumentUris.Of(TestPaths.Script("test.lua")).ToString(), offer.DocumentUri.ToString());
		Assert.AreEqual("local a = 1", offer.DocumentText);
		Assert.AreEqual("Add using", offer.Payload.Title);
		Assert.AreEqual(1, offer.Payload.Data?.GetProperty("id").GetInt32());
	}

	[TestMethod]
	public void Parse_CommandThatTheServerExecutes_IsMappedWithItsTitleAndArguments()
	{
		var response = new CodeActionResponse([
			new CodeActionPayload
			{
				Title = "Mark as defined global",
				Command = new CommandPayload("Set config", "lua.setConfig", [Element("""{ "key": "Lua.diagnostics.globals" }"""), Element("7")]),
			},
		]);

		CodeAction action = Parse(response, s_resolvingServer)[0];

		Assert.IsNull(action.Edit);
		Assert.AreEqual("Set config", action.Command!.Title);
		Assert.AreEqual("lua.setConfig", action.Command.Name);
		Assert.HasCount(2, action.Command.Arguments);
		Assert.AreEqual("Lua.diagnostics.globals", ((JsonElement)action.Command.Arguments[0]!).GetProperty("key").GetString());
		Assert.AreEqual(7, ((JsonElement)action.Command.Arguments[1]!).GetInt32());
	}

	[TestMethod]
	public void Parse_CommandWithoutATitle_TakesTheTitleOfTheAction()
	{
		var response = new CodeActionResponse([
			new CodeActionPayload { Title = "Mark as defined global", Command = new CommandPayload(null, "lua.setConfig", null) },
		]);

		CodeAction action = Parse(response, s_resolvingServer)[0];

		Assert.AreEqual("Mark as defined global", action.Command!.Title);
		Assert.IsEmpty(action.Command.Arguments);
	}

	[TestMethod]
	public void Parse_CommandThatTheServerDoesNotExecute_DropsTheWholeAction()
	{
		var response = new CodeActionResponse([
			new CodeActionPayload { Title = "Nested", Command = new CommandPayload("Nested", "roslyn.client.nestedCodeAction", [Element("{}")]) },

			new CodeActionPayload
			{
				Title = "Fix",
				Data = Element("{}"),
				Command = new CommandPayload("Fix", "roslyn.client.fixAllCodeAction", null),
			},

			new CodeActionPayload { Title = "Mark as defined global", Command = new CommandPayload("Set config", "lua.setConfig", null) },
		]);

		IReadOnlyList<CodeAction> actions = Parse(response, s_resolvingServer);

		Assert.HasCount(1, actions);
		Assert.AreEqual("Mark as defined global", actions[0].Title);
	}

	private static IReadOnlyList<CodeAction> ParseWithClientActions(
		CodeActionResponse response,
		Func<ClientCodeActionCommand, IReadOnlyList<ClientCodeAction>?> clientCodeActions,
		NegotiatedServerCapabilities? capabilities = null,
		ILogger? logger = null
	)
	{
		return CodeActionResponseParser.Parse(
			response,
			request: new CodeActionRequest(TestDocumentUris.Of(TestPaths.Script("test.lua")), "local a = 1", new TextRange(0, 0)),
			connectionGeneration: 1,
			capabilities: capabilities ?? s_resolvingServer,
			identityPolicy: TestPaths.IdentityPolicy,
			logger,
			clientCodeActions: clientCodeActions
		);
	}

	[TestMethod]
	public void Parse_CommandThatTheServerDoesNotExecute_IsReplacedInPlaceByTheActionsTheFactoryBuilds()
	{
		var response = new CodeActionResponse([
			new CodeActionPayload { Title = "Mark as defined global", Command = new CommandPayload("Set config", "lua.setConfig", null) },
			new CodeActionPayload { Title = "Menu", Command = new CommandPayload("Menu", "client.menu", [Element("""{ "items": 2 }""")]) },
			new CodeActionPayload { Title = "Add using", Data = Element("""{ "id": 1 }""") },
		]);

		ClientCodeActionCommand? seen = null;

		IReadOnlyList<CodeAction> actions = ParseWithClientActions(
			response,

			command =>
			{
				seen = command;

				return
				[
					new ClientCodeAction
					{
						Title = "Menu",
						Kind = "quickfix",

						Children =
						[
							new ClientCodeAction
							{
								Title = "Run",
								ResolveMethod = "client/resolve",
								ResolveParameters = Element("""{ "scope": "Document" }"""),
							},

							new ClientCodeAction { Title = "Nothing to resolve" },
						],
					},
				];
			}
		);

		Assert.AreEqual("Menu", seen?.Title);
		Assert.AreEqual("client.menu", seen?.Name);
		Assert.AreEqual(2, seen?.Arguments[0].GetProperty("items").GetInt32());
		Assert.AreSequenceEqual(["Mark as defined global", "Menu", "Add using"], actions.Select(action => action.Title));

		CodeAction menu = actions[1];
		CodeAction run = Assert.ContainsSingle(menu.Children);

		Assert.AreEqual("quickfix", menu.Kind);
		Assert.IsNull(menu.Data);
		Assert.AreEqual("Run", run.Title);

		var offer = (CodeActionOffer)run.Data!;

		Assert.AreEqual("client/resolve", offer.Resolution?.Method);
		Assert.AreEqual("Document", offer.Resolution?.Parameters.GetProperty("scope").GetString());
		Assert.AreEqual("local a = 1", offer.DocumentText);
		Assert.AreEqual("Run", offer.Payload.Title);
	}

	[TestMethod]
	public void Parse_CommandThatTheServerDoesNotExecute_IsDroppedWhenTheFactoryOffersNothingOrOffersNoAction()
	{
		var response = new CodeActionResponse([new CodeActionPayload { Title = "Menu", Command = new CommandPayload("Menu", "client.menu", null) }]);

		Assert.IsEmpty(ParseWithClientActions(response, static _ => null));
		Assert.IsEmpty(ParseWithClientActions(response, static _ => []));

		// An entry without children and without parameters is nothing the user can choose, and a submenu of such entries is nothing either.
		Assert.IsEmpty(ParseWithClientActions(response, static _ => [new ClientCodeAction { Title = "Menu" }]));

		Assert.IsEmpty(
			ParseWithClientActions(
				response,
				static _ => [new ClientCodeAction { Title = "Menu", Children = [new ClientCodeAction { Title = "Empty" }] }]
			)
		);
	}

	[TestMethod]
	public void Parse_CommandThatTheServerDoesNotExecute_IsDroppedAndLoggedWhenTheFactoryThrows()
	{
		var logger = new RecordingLogger();

		var response = new CodeActionResponse([
			new CodeActionPayload { Title = "Menu", Command = new CommandPayload("Menu", "client.menu", null) },
			new CodeActionPayload { Title = "Mark as defined global", Command = new CommandPayload("Set config", "lua.setConfig", null) },
		]);

		IReadOnlyList<CodeAction> actions = ParseWithClientActions(
			response,
			static _ => throw new InvalidOperationException("The menu does not parse."),
			logger: logger
		);

		Assert.AreEqual("Mark as defined global", Assert.ContainsSingle(actions).Title);
		Assert.IsTrue(logger.Entries.Any(entry => entry.Level == LogLevel.Warning && entry.ExceptionMessage == "The menu does not parse."));
	}

	[TestMethod]
	public void Parse_CommandThatTheServerDoesNotExecute_IsDroppedWhenTheServerResolvesNothing()
	{
		var response = new CodeActionResponse([new CodeActionPayload { Title = "Menu", Command = new CommandPayload("Menu", "client.menu", null) }]);

		bool asked = false;

		IReadOnlyList<CodeAction> actions = ParseWithClientActions(
			response,

			_ =>
			{
				asked = true;
				return [new ClientCodeAction { Title = "Run", ResolveParameters = Element("{}") }];
			},

			capabilities: new NegotiatedServerCapabilities { ExecuteCommandNames = ["lua.setConfig"] }
		);

		Assert.IsEmpty(actions);
		Assert.IsFalse(asked);
	}

	[TestMethod]
	public void Parse_CommandThatTheServerExecutes_IsNeverHandedToTheFactory()
	{
		var response = new CodeActionResponse([
			new CodeActionPayload { Title = "Mark as defined global", Command = new CommandPayload("Set config", "lua.setConfig", null) },
		]);

		IReadOnlyList<CodeAction> actions = ParseWithClientActions(
			response,
			static _ => throw new InvalidOperationException("Not for this command.")
		);

		Assert.AreEqual("lua.setConfig", Assert.ContainsSingle(actions).Command?.Name);
	}

	[TestMethod]
	public void Parse_ActionWithAnEditAndACommand_KeepsBoth()
	{
		string targetPath = TestPaths.Script("test.lua");

		var response = new CodeActionResponse([
			new CodeActionPayload
			{
				Title = "Fix and configure",
				Command = new CommandPayload("Set config", "lua.setConfig", null),

				Edit = new WorkspaceEditPayload(
					changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
					{
						[new Uri(targetPath).AbsoluteUri] =
						[
							new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)), "x"),
						],
					},

					documentChanges: null
				),
			},
		]);

		CodeAction action = Parse(response, s_resolvingServer)[0];

		Assert.IsNotNull(action.Edit);
		Assert.AreEqual("lua.setConfig", action.Command!.Name);
	}

	[TestMethod]
	public void ParseResolved_ReturnsTheActionWithItsEditAndKeepsTheOffer()
	{
		string targetPath = TestPaths.Script("test.lua");

		var offered = new CodeActionPayload
		{
			Title = "Add using",
			Kind = "quickfix",
			IsPreferred = true,
			Data = Element("""{ "id": 1 }"""),
		};

		var offer = new CodeActionOffer(
			Payload: offered,
			DocumentUri: TestDocumentUris.Of(targetPath),
			DocumentText: "local a = 1",
			ConnectionGeneration: 1
		);

		CodeActionPayload resolved = offered with
		{
			Edit = new WorkspaceEditPayload(
				changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
				{
					[new Uri(targetPath).AbsoluteUri] =
					[
						new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 0)), "using X;\n"),
					],
				},

				documentChanges: null
			),
		};

		CodeAction? action = CodeActionResponseParser.ParseResolved(
			resolved,
			offer,
			capabilities: s_resolvingServer,
			identityPolicy: TestPaths.IdentityPolicy
		);

		Assert.IsNotNull(action);
		Assert.AreEqual("using X;\n", action.Edit!.DocumentEdits[0].TextEdits[0].NewText);
		Assert.AreSame(offer, action.Data);
	}

	[TestMethod]
	public void ParseResolved_TakesTheTitleTheKindAndThePreferredFlagTheAnswerOmitsFromTheOffer()
	{
		string targetPath = TestPaths.Script("test.lua");

		var offered = new CodeActionPayload
		{
			Title = "Add using",
			Kind = "quickfix",
			IsPreferred = true,
			Data = Element("{}"),
		};

		var resolved = new CodeActionPayload
		{
			Edit = new WorkspaceEditPayload(
				changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
				{
					[new Uri(targetPath).AbsoluteUri] =
					[
						new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 0)), "x"),
					],
				},

				documentChanges: null
			),
		};

		CodeAction? action = CodeActionResponseParser.ParseResolved(
			resolved,
			offer: new CodeActionOffer(Payload: offered, DocumentUri: TestDocumentUris.Of(targetPath), DocumentText: "text", ConnectionGeneration: 1),
			capabilities: s_resolvingServer,
			identityPolicy: TestPaths.IdentityPolicy
		);

		Assert.AreEqual("Add using", action?.Title);
		Assert.AreEqual("quickfix", action?.Kind);
		Assert.IsTrue(action?.IsPreferred);
	}

	[TestMethod]
	public void ParseResolved_AnswerWithoutAnEditOrACommandTheServerExecutes_ReturnsNull()
	{
		var offered = new CodeActionPayload { Title = "Add using", Data = Element("{}") };

		var offer = new CodeActionOffer(
			Payload: offered,
			DocumentUri: TestDocumentUris.Of(TestPaths.Script("test.lua")),
			DocumentText: "text",
			ConnectionGeneration: 1
		);

		Assert.IsNull(
			CodeActionResponseParser.ParseResolved(resolved: offered, offer, capabilities: s_resolvingServer, identityPolicy: TestPaths.IdentityPolicy)
		);

		CodeActionPayload clientSide = offered with { Command = new CommandPayload("Nested", "roslyn.client.nestedCodeAction", null) };

		Assert.IsNull(
			CodeActionResponseParser.ParseResolved(resolved: clientSide, offer, capabilities: s_resolvingServer, identityPolicy: TestPaths.IdentityPolicy)
		);
	}
}
