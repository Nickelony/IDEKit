using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Covers how the dynamic registrations of a server reach the negotiated capabilities and the capabilities
/// the client advertises.
/// </summary>
[TestClass]
public sealed class DynamicRegistrationTests
{
	private static readonly InitializeResponse s_hoverServer = WireJsonTestHelpers.Deserialize<InitializeResponse>(
		"""{ "capabilities": { "textDocumentSync": 2, "hoverProvider": true } }"""
	);

	private static ConnectionState ReadyState(InitializeResponse? response = null, long generation = 1)
	{
		var state = new ConnectionState(requireTextDocumentSynchronization: false, new DynamicCapabilityMerger(NullLogger.Instance));
		state.SetActiveSession(ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation, process: null));
		state.CaptureServerCapabilitiesForGeneration(generation, response ?? s_hoverServer);
		state.MarkCapabilityReadyForGeneration(generation);

		return state;
	}

	private static DynamicCapabilityDescriptor Registration(string id, string method, string? optionsJson = null) =>
		new(id, method, optionsJson is null ? null : JsonDocument.Parse(optionsJson).RootElement.Clone());

	[TestMethod]
	public void TryRegisterCapabilities_KeepsTheNameAndTheVersionOfTheServer()
	{
		ConnectionState state = ReadyState(
			WireJsonTestHelpers.Deserialize<InitializeResponse>(
				"""{ "capabilities": { "textDocumentSync": 2 }, "serverInfo": { "name": "demo-ls", "version": "1.2.3" } }"""
			)
		);

		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/hover")]));

		Assert.IsTrue(state.Capabilities.SupportsHover);
		Assert.AreEqual("demo-ls", state.Capabilities.ServerName);
		Assert.AreEqual("1.2.3", state.Capabilities.ServerVersion);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));

		Assert.AreEqual("demo-ls", state.Capabilities.ServerName);
		Assert.AreEqual("1.2.3", state.Capabilities.ServerVersion);
	}

	[TestMethod]
	public void TryRegisterCapabilities_BeforeTheInitializeAnswer_StillKeepsTheNameOfTheServer()
	{
		var state = new ConnectionState(requireTextDocumentSynchronization: false, new DynamicCapabilityMerger(NullLogger.Instance));
		state.SetActiveSession(ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(1, process: null));

		// The registration waits for the initialize answer, so it changes nothing that a reader sees yet.
		Assert.IsFalse(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/hover")]));

		state.CaptureServerCapabilitiesForGeneration(
			1,
			WireJsonTestHelpers.Deserialize<InitializeResponse>(
				"""{ "capabilities": { "textDocumentSync": 2 }, "serverInfo": { "name": "demo-ls" } }"""
			)
		);

		Assert.IsTrue(state.Capabilities.SupportsHover);
		Assert.AreEqual("demo-ls", state.Capabilities.ServerName);
		Assert.IsNull(state.Capabilities.ServerVersion);
	}

	[TestMethod]
	public void TryRegisterCapabilities_TheDefinitionRelatives_ReachTheirOwnFlags()
	{
		ConnectionState state = ReadyState();

		Assert.IsTrue(
			state.TryRegisterCapabilities(
				1,

				[
					Registration("1", "textDocument/typeDefinition"),
					Registration("2", "textDocument/declaration"),
					Registration("3", "textDocument/implementation", """{ "documentSelector": null }"""),
				]
			)
		);

		Assert.IsTrue(state.Capabilities.SupportsTypeDefinition);
		Assert.IsTrue(state.Capabilities.SupportsDeclaration);
		Assert.IsTrue(state.Capabilities.SupportsImplementation);
		Assert.IsFalse(state.Capabilities.SupportsDefinition);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1", "2", "3"]));

		Assert.IsFalse(state.Capabilities.SupportsTypeDefinition);
		Assert.IsFalse(state.Capabilities.SupportsDeclaration);
		Assert.IsFalse(state.Capabilities.SupportsImplementation);
	}

	[TestMethod]
	public void TryRegisterCapabilities_SelectionRange_ReachesItsFlag()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsSelectionRanges);
		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/selectionRange")]));
		Assert.IsTrue(state.Capabilities.SupportsSelectionRanges);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
		Assert.IsFalse(state.Capabilities.SupportsSelectionRanges);
	}

	[TestMethod]
	public void TryRegisterCapabilities_DocumentLink_ReachesItsFlag()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsDocumentLinks);
		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/documentLink")]));
		Assert.IsTrue(state.Capabilities.SupportsDocumentLinks);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
		Assert.IsFalse(state.Capabilities.SupportsDocumentLinks);
	}

	[TestMethod]
	public void TryRegisterCapabilities_InlayHint_ReachesItsFlag()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsInlayHints);
		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/inlayHint")]));
		Assert.IsTrue(state.Capabilities.SupportsInlayHints);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
		Assert.IsFalse(state.Capabilities.SupportsInlayHints);
	}

	[TestMethod]
	public void TryRegisterCapabilities_InlineCompletion_ReachesItsFlag()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsInlineCompletions);
		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/inlineCompletion")]));
		Assert.IsTrue(state.Capabilities.SupportsInlineCompletions);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
		Assert.IsFalse(state.Capabilities.SupportsInlineCompletions);
	}

	[TestMethod]
	public void TryRegisterCapabilities_CodeLens_ReachesItsFlag()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsCodeLenses);
		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/codeLens")]));
		Assert.IsTrue(state.Capabilities.SupportsCodeLenses);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
		Assert.IsFalse(state.Capabilities.SupportsCodeLenses);
	}

	[TestMethod]
	public void TryRegisterCapabilities_CallAndTypeHierarchy_ReachTheirFlags()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsCallHierarchy);
		Assert.IsFalse(state.Capabilities.SupportsTypeHierarchy);

		Assert.IsTrue(
			state.TryRegisterCapabilities(
				1,
				[Registration("1", "textDocument/prepareCallHierarchy"), Registration("2", "textDocument/prepareTypeHierarchy")]
			)
		);

		Assert.IsTrue(state.Capabilities.SupportsCallHierarchy);
		Assert.IsTrue(state.Capabilities.SupportsTypeHierarchy);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
		Assert.IsFalse(state.Capabilities.SupportsCallHierarchy);
		Assert.IsTrue(state.Capabilities.SupportsTypeHierarchy);
	}

	[TestMethod]
	public void TryRegisterCapabilities_DocumentColor_ReachesItsFlag()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsDocumentColors);
		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/documentColor")]));
		Assert.IsTrue(state.Capabilities.SupportsDocumentColors);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
		Assert.IsFalse(state.Capabilities.SupportsDocumentColors);
	}

	[TestMethod]
	public void TryRegisterCapabilities_LinkedEditingRange_ReachesItsFlag()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsLinkedEditing);
		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/linkedEditingRange")]));
		Assert.IsTrue(state.Capabilities.SupportsLinkedEditing);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
		Assert.IsFalse(state.Capabilities.SupportsLinkedEditing);
	}

	[TestMethod]
	public void TryRegisterCapabilities_InlineValue_ReachesItsFlag()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsInlineValues);
		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/inlineValue")]));
		Assert.IsTrue(state.Capabilities.SupportsInlineValues);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
		Assert.IsFalse(state.Capabilities.SupportsInlineValues);
	}

	[TestMethod]
	public void TryRegisterCapabilities_DocumentHighlight_ReachesItsFlag()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsDocumentHighlights);
		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/documentHighlight")]));
		Assert.IsTrue(state.Capabilities.SupportsDocumentHighlights);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
		Assert.IsFalse(state.Capabilities.SupportsDocumentHighlights);
	}

	[TestMethod]
	public void TryRegisterCapabilities_PartialFormatting_ReachesItsFlagsAndTriggerCharacters()
	{
		ConnectionState state = ReadyState();

		Assert.IsTrue(
			state.TryRegisterCapabilities(
				1,

				[
					Registration("1", "textDocument/rangeFormatting"),
					Registration("2", "textDocument/onTypeFormatting", """{ "firstTriggerCharacter": "}", "moreTriggerCharacter": [";"] }"""),
				]
			)
		);

		Assert.IsTrue(state.Capabilities.SupportsRangeFormatting);
		Assert.IsTrue(state.Capabilities.SupportsOnTypeFormatting);
		Assert.AreSequenceEqual(["}", ";"], [.. state.Capabilities.OnTypeFormattingTriggerCharacters]);
		Assert.IsFalse(state.Capabilities.SupportsFormatting);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1", "2"]));

		Assert.IsFalse(state.Capabilities.SupportsRangeFormatting);
		Assert.IsFalse(state.Capabilities.SupportsOnTypeFormatting);
		Assert.IsEmpty(state.Capabilities.OnTypeFormattingTriggerCharacters);
	}

	[TestMethod]
	public void TryRegisterCapabilities_AFlagCapability_ReachesTheNegotiatedCapabilities()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsDefinition);
		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/definition")]));

		Assert.IsTrue(state.Capabilities.SupportsDefinition);
		Assert.IsTrue(state.Capabilities.SupportsHover);
	}

	[TestMethod]
	public void TryRegisterCapabilities_ARegistrationWithOptions_CarriesTheOptionsIntoTheCapability()
	{
		ConnectionState state = ReadyState();

		state.TryRegisterCapabilities(
			1,

			[
				Registration(
					"1",
					"textDocument/completion",
					"""{ "documentSelector": null, "triggerCharacters": [".", ":"], "resolveProvider": true }"""
				),
			]
		);

		Assert.IsTrue(state.Capabilities.SupportsCompletion);
		Assert.IsTrue(state.Capabilities.SupportsCompletionResolve);
		Assert.AreSequenceEqual([".", ":"], [.. state.Capabilities.CompletionTriggerCharacters]);
	}

	[TestMethod]
	public void TryRegisterCapabilities_OneMethodRegisteredForSeveralLanguages_UnitesTheTriggerCharactersAndOrsTheFlags()
	{
		ConnectionState state = ReadyState();

		state.TryRegisterCapabilities(
			1,

			[
				Registration(
					"1",
					"textDocument/completion",
					"""{ "documentSelector": [{ "language": "a" }], "triggerCharacters": [".", ":"], "resolveProvider": true }"""
				),

				Registration(
					"2",
					"textDocument/completion",
					"""{ "documentSelector": [{ "language": "b" }], "triggerCharacters": [":", "("], "resolveProvider": false }"""
				),
			]
		);

		Assert.AreSequenceEqual([".", ":", "("], [.. state.Capabilities.CompletionTriggerCharacters]);
		Assert.IsTrue(state.Capabilities.SupportsCompletionResolve);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));

		Assert.AreSequenceEqual([":", "("], [.. state.Capabilities.CompletionTriggerCharacters]);
		Assert.IsFalse(state.Capabilities.SupportsCompletionResolve);
	}

	[TestMethod]
	public void TryRegisterCapabilities_OfAMethodTheServerAlsoStatedStatically_CombinesTheStaticOptionsWithTheRegistration()
	{
		ConnectionState state = ReadyState(
			WireJsonTestHelpers.Deserialize<InitializeResponse>(
				"""
				{ "capabilities": { "textDocumentSync": 2,
				  "completionProvider": { "triggerCharacters": ["."], "resolveProvider": true },
				  "codeActionProvider": { "codeActionKinds": ["quickfix"], "resolveProvider": true } } }
				"""
			)
		);

		state.TryRegisterCapabilities(
			1,

			[
				Registration("1", "textDocument/completion", """{ "documentSelector": [{ "language": "x" }], "triggerCharacters": [":"] }"""),
				Registration("2", "textDocument/codeAction", """{ "documentSelector": [{ "language": "x" }], "codeActionKinds": ["refactor"] }"""),
			]
		);

		Assert.AreSequenceEqual([".", ":"], [.. state.Capabilities.CompletionTriggerCharacters]);
		Assert.IsTrue(state.Capabilities.SupportsCompletionResolve);
		Assert.AreSequenceEqual(["quickfix", "refactor"], [.. state.Capabilities.CodeActionKinds]);
		Assert.IsTrue(state.Capabilities.SupportsCodeActionResolve);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1", "2"]));

		Assert.AreSequenceEqual(["."], [.. state.Capabilities.CompletionTriggerCharacters]);
		Assert.AreSequenceEqual(["quickfix"], [.. state.Capabilities.CodeActionKinds]);
	}

	[TestMethod]
	public void TryRegisterCapabilities_OfAMethodTheServerStatedAsAFlag_TakesTheOptionsOfTheRegistration()
	{
		ConnectionState state = ReadyState(
			WireJsonTestHelpers.Deserialize<InitializeResponse>("""{ "capabilities": { "textDocumentSync": 2, "workspaceSymbolProvider": true } }""")
		);

		state.TryRegisterCapabilities(1, [Registration("1", "workspace/symbol", """{ "resolveProvider": true }""")]);

		Assert.IsTrue(state.Capabilities.SupportsWorkspaceSymbols);
		Assert.IsTrue(state.Capabilities.SupportsWorkspaceSymbolResolve);
	}

	[TestMethod]
	public void TryRegisterCapabilities_TwoRegistrationsWithOneIdentifierInOneRequest_LeaveTheLaterOne()
	{
		ConnectionState state = ReadyState();

		state.TryRegisterCapabilities(
			1,

			[
				Registration("1", "textDocument/completion", """{ "triggerCharacters": ["."] }"""),
				Registration("1", "textDocument/completion", """{ "triggerCharacters": [":"] }"""),
			]
		);

		Assert.AreSequenceEqual([":"], [.. state.Capabilities.CompletionTriggerCharacters]);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));

		Assert.IsFalse(state.Capabilities.SupportsCompletion);
	}

	[TestMethod]
	public void TryRegisterCapabilities_OneMethodRegisteredTwice_WithAndWithoutOptions_KeepsTheOptionsOfEither()
	{
		ConnectionState state = ReadyState();

		state.TryRegisterCapabilities(
			1,

			[
				Registration("1", "textDocument/signatureHelp"),
				Registration("2", "textDocument/signatureHelp", """{ "triggerCharacters": ["("], "retriggerCharacters": [","] }"""),
			]
		);

		Assert.IsTrue(state.Capabilities.SupportsSignatureHelp);
		Assert.AreSequenceEqual(["("], [.. state.Capabilities.SignatureHelpTriggerCharacters]);
		Assert.AreSequenceEqual([","], [.. state.Capabilities.SignatureHelpRetriggerCharacters]);
	}

	[TestMethod]
	public void TryRegisterCapabilities_TheSemanticTokensProviderRegisteredTwice_KeepsTheLaterLegend()
	{
		ConnectionState state = ReadyState();

		state.TryRegisterCapabilities(
			1,

			[
				Registration(
					"1",
					"textDocument/semanticTokens",
					"""{ "legend": { "tokenTypes": ["a", "b"], "tokenModifiers": [] }, "full": true }"""
				),

				Registration("2", "textDocument/semanticTokens", """{ "legend": { "tokenTypes": ["c"], "tokenModifiers": [] }, "full": true }"""),
			]
		);

		Assert.AreSequenceEqual(["c"], [.. state.Capabilities.SemanticTokenTypes]);
	}

	[TestMethod]
	public void TryUnregisterCapabilities_RemovesTheRegisteredCapabilityButKeepsTheStaticOne()
	{
		ConnectionState state = ReadyState();
		state.TryRegisterCapabilities(1, [Registration("1", "textDocument/definition"), Registration("2", "textDocument/hover")]);

		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1", "2", "unknown"]));

		Assert.IsFalse(state.Capabilities.SupportsDefinition);
		Assert.IsTrue(state.Capabilities.SupportsHover);
	}

	[TestMethod]
	public void TryRegisterCapabilities_ARepeatedIdentifier_ReplacesTheEarlierRegistration()
	{
		ConnectionState state = ReadyState();

		state.TryRegisterCapabilities(1, [Registration("1", "textDocument/definition")]);
		state.TryRegisterCapabilities(1, [Registration("1", "textDocument/references")]);

		Assert.IsFalse(state.Capabilities.SupportsDefinition);
		Assert.IsTrue(state.Capabilities.SupportsReferences);
	}

	[TestMethod]
	public void TryRegisterCapabilities_ARegistrationThatChangesNothing_ReportsNoChange()
	{
		ConnectionState state = ReadyState();

		Assert.IsTrue(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/definition")]));
		Assert.IsFalse(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/definition")]));
		Assert.IsFalse(state.TryRegisterCapabilities(1, [Registration("2", "textDocument/definition")]));
	}

	[TestMethod]
	public void TryUnregisterCapabilities_AnIdentifierNothingRegistered_ReportsNoChange()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.TryUnregisterCapabilities(1, ["unknown"]));

		state.TryRegisterCapabilities(1, [Registration("1", "textDocument/definition")]);

		Assert.IsFalse(state.TryUnregisterCapabilities(1, ["unknown"]));
		Assert.IsTrue(state.TryUnregisterCapabilities(1, ["1"]));
	}

	[TestMethod]
	public void TryRegisterCapabilities_ForAStaleGeneration_ChangesNothing()
	{
		ConnectionState state = ReadyState(generation: 2);

		Assert.IsFalse(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/definition")]));
		Assert.IsFalse(state.Capabilities.SupportsDefinition);
	}

	[TestMethod]
	public void TryRegisterCapabilities_ForAMethodTheClientDoesNotHonor_ChangesNothing()
	{
		ConnectionState state = ReadyState();
		NegotiatedServerCapabilities before = state.Capabilities;

		state.TryRegisterCapabilities(1, [Registration("1", "textDocument/moniker")]);

		Assert.AreEqual(before, state.Capabilities);
	}

	[TestMethod]
	public void TryRegisterCapabilities_BeforeTheCapabilitiesAreCaptured_AppliesOnceTheyAre()
	{
		var state = new ConnectionState(requireTextDocumentSynchronization: false, new DynamicCapabilityMerger(NullLogger.Instance));
		state.SetActiveSession(ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(1, process: null));

		// The registration waits, so the published capabilities stay as they were.
		Assert.IsFalse(state.TryRegisterCapabilities(1, [Registration("1", "textDocument/definition")]));
		Assert.IsFalse(state.Capabilities.SupportsDefinition);

		state.CaptureServerCapabilitiesForGeneration(1, s_hoverServer);

		Assert.IsTrue(state.Capabilities.SupportsDefinition);
		Assert.IsTrue(state.Capabilities.SupportsHover);
	}

	[TestMethod]
	public void TryRegisterCapabilities_FileWatchers_ReachTheNegotiatedCapabilitiesInRegistrationOrder()
	{
		ConnectionState state = ReadyState();

		state.TryRegisterCapabilities(
			1,

			[
				Registration(
					"w1",
					"workspace/didChangeWatchedFiles",

					"""
					{ "watchers": [
					  { "globPattern": "**/*.lua", "kind": 3 },
					  { "globPattern": { "baseUri": "file:///repo", "pattern": "*.json" } },
					  { "globPattern": { "baseUri": { "uri": "file:///other", "name": "other" }, "pattern": "*.md" }, "kind": 4 },
					  { "kind": 7 }
					] }
					"""
				),
			]
		);

		Assert.AreSequenceEqual(
			[
				new FileSystemWatcherPayload("**/*.lua", BaseUri: null, WatchKinds.Create | WatchKinds.Change),
				new FileSystemWatcherPayload("*.json", "file:///repo", WatchKinds.Create | WatchKinds.Change | WatchKinds.Delete),
				new FileSystemWatcherPayload("*.md", "file:///other", WatchKinds.Delete),
			],

			[.. state.Capabilities.FileWatchers]
		);

		state.TryUnregisterCapabilities(1, ["w1"]);

		Assert.IsEmpty(state.Capabilities.FileWatchers);
	}

	[TestMethod]
	public void TryRegisterCapabilities_FileWatchersOfAnotherMemberCasing_AreReadWithTheMessageOptions()
	{
		ConnectionState state = ReadyState();

		state.TryRegisterCapabilities(1, [Registration("w1", "workspace/didChangeWatchedFiles", """{ "Watchers": [ { "globPattern": "**/*.lua", "kind": 1 } ] }""")]);

		Assert.AreSequenceEqual([new FileSystemWatcherPayload("**/*.lua", BaseUri: null, WatchKinds.Create)], [.. state.Capabilities.FileWatchers]);
	}

	[TestMethod]
	public void TryRegisterCapabilities_PullDiagnosticSources_ListTheStaticAndTheRegisteredIdentifiers()
	{
		ConnectionState state = ReadyState(
			WireJsonTestHelpers.Deserialize<InitializeResponse>(
				"""{ "capabilities": { "textDocumentSync": 2, "diagnosticProvider": { "identifier": "static", "interFileDependencies": false, "workspaceDiagnostics": false } } }"""
			)
		);

		Assert.AreSequenceEqual(["static"], [.. state.Capabilities.PullDiagnosticIdentifiers]);
		Assert.IsFalse(state.Capabilities.SupportsWorkspaceDiagnostics);

		state.TryRegisterCapabilities(
			1,

			[
				Registration(
					"d1",
					"textDocument/diagnostic",
					"""{ "identifier": "project", "interFileDependencies": true, "workspaceDiagnostics": true }"""
				),

				Registration("d2", "textDocument/diagnostic", """{ "identifier": "static" }"""),
				Registration("d3", "textDocument/diagnostic", """{ "interFileDependencies": false, "workspaceDiagnostics": false }"""),
			]
		);

		Assert.IsTrue(state.Capabilities.SupportsPullDiagnostics);
		Assert.IsTrue(state.Capabilities.SupportsWorkspaceDiagnostics);
		Assert.AreSequenceEqual(["static", "project", null], [.. state.Capabilities.PullDiagnosticIdentifiers]);
	}

	[TestMethod]
	public void TryRegisterCapabilities_APullSourceOnAServerWithoutOne_MakesTheServerPullable()
	{
		ConnectionState state = ReadyState();

		Assert.IsFalse(state.Capabilities.SupportsPullDiagnostics);
		Assert.IsEmpty(state.Capabilities.PullDiagnosticIdentifiers);

		state.TryRegisterCapabilities(1, [Registration("d1", "textDocument/diagnostic", """{ "identifier": "only" }""")]);

		Assert.IsTrue(state.Capabilities.SupportsPullDiagnostics);
		Assert.AreSequenceEqual(["only"], [.. state.Capabilities.PullDiagnosticIdentifiers]);
	}

	[TestMethod]
	public void Capabilities_AfterTheConnectionIsDetached_DropTheRegistrations()
	{
		ConnectionState state = ReadyState();
		state.TryRegisterCapabilities(1, [Registration("1", "textDocument/definition")]);

		state.DetachActiveSession();
		state.SetActiveSession(ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(2, process: null));
		state.CaptureServerCapabilitiesForGeneration(2, s_hoverServer);

		Assert.IsFalse(state.Capabilities.SupportsDefinition);
	}

	[TestMethod]
	public void CapabilitySnapshot_AfterARegistration_IsANewSnapshotThatEarlierReadersKeep()
	{
		ConnectionState state = ReadyState();
		NegotiatedServerCapabilities before = state.Capabilities;

		state.TryRegisterCapabilities(1, [Registration("1", "textDocument/definition")]);

		Assert.IsFalse(before.SupportsDefinition);
		Assert.IsTrue(state.Capabilities.SupportsDefinition);
		Assert.AreNotEqual(before, state.Capabilities);
	}

	[TestMethod]
	public void Build_WhenHonoringRegistration_AdvertisesItForTheHonoredCapabilitiesTheHostDeclares()
	{
		JsonObject actual = ClientCapabilitiesBuilder.Build(
			clientCapabilities: JsonNode.Parse(
				"""
				{
				  "workspace": { "symbol": { "dynamicRegistration": false } },
				  "textDocument": {
				    "hover": { "dynamicRegistration": false },
				    "synchronization": { "dynamicRegistration": false },
				    "moniker": { "dynamicRegistration": true }
				  }
				}
				"""
			),

			hooks: new LanguageServerClientHooks(),
			logger: NullLogger.Instance,
			honorDynamicRegistration: true
		);

		Assert.IsTrue((bool)actual["workspace"]!["symbol"]!["dynamicRegistration"]!);
		Assert.IsTrue((bool)actual["textDocument"]!["hover"]!["dynamicRegistration"]!);
		Assert.IsFalse((bool)actual["textDocument"]!["synchronization"]!["dynamicRegistration"]!);
		Assert.IsFalse((bool)actual["textDocument"]!["moniker"]!["dynamicRegistration"]!);
	}

	[TestMethod]
	public void Build_WhenHonoringRegistration_LeavesOutTheWatchedFilesTheHostDoesNotDeclare()
	{
		JsonObject actual = ClientCapabilitiesBuilder.Build(
			clientCapabilities: null,
			hooks: new LanguageServerClientHooks(),
			logger: NullLogger.Instance,
			honorDynamicRegistration: true
		);

		Assert.IsNull(actual["workspace"]?["didChangeWatchedFiles"]);
		Assert.IsNull(actual["textDocument"]);
	}

	[TestMethod]
	public void Build_WhenHonoringRegistration_KeepsTheMembersOfTheWatchedFilesTheHostDeclares()
	{
		JsonObject actual = ClientCapabilitiesBuilder.Build(
			clientCapabilities: JsonNode.Parse(
				"""{ "workspace": { "didChangeWatchedFiles": { "dynamicRegistration": false, "relativePatternSupport": true } } }"""
			),

			hooks: new LanguageServerClientHooks(),
			logger: NullLogger.Instance,
			honorDynamicRegistration: true
		);

		JsonNode watched = actual["workspace"]!["didChangeWatchedFiles"]!;

		Assert.IsTrue((bool)watched["dynamicRegistration"]!);
		Assert.IsTrue((bool)watched["relativePatternSupport"]!);
	}

	[TestMethod]
	public void Build_WithoutHonoringRegistration_KeepsEveryFlagOff()
	{
		JsonObject actual = ClientCapabilitiesBuilder.Build(
			JsonNode.Parse(
				"""{ "workspace": { "symbol": { "dynamicRegistration": true } }, "textDocument": { "hover": { "dynamicRegistration": true } } }"""
			),

			new LanguageServerClientHooks(),
			NullLogger.Instance
		);

		Assert.IsFalse((bool)actual["workspace"]!["symbol"]!["dynamicRegistration"]!);
		Assert.IsFalse((bool)actual["textDocument"]!["hover"]!["dynamicRegistration"]!);
		Assert.IsNull(actual["workspace"]!["didChangeWatchedFiles"]);
	}
}
