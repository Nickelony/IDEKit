namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class NegotiatedServerCapabilitiesConversionTests
{
	private static InitializeResponse Response(string capabilitiesJson) =>
		WireJsonTestHelpers.Deserialize<InitializeResponse>($$"""{ "capabilities": {{capabilitiesJson}} }""");

	[TestMethod]
	[DataRow("""{ "textDocumentSync": { "change": 2, "willSave": true, "willSaveWaitUntil": true } }""", true, true)]
	[DataRow("""{ "textDocumentSync": { "change": 2, "willSave": true } }""", true, false)]
	[DataRow("""{ "textDocumentSync": { "change": 2, "willSaveWaitUntil": true } }""", false, true)]
	[DataRow("""{ "textDocumentSync": 2 }""", false, false)]
	[DataRow("""{ }""", false, false)]
	public void FromInitializeResponse_ReadsTheWillSaveOptions(string capabilitiesJson, bool expectedWillSave, bool expectedWillSaveWaitUntil)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(capabilitiesJson),
			requireTextDocumentSynchronization: false
		);

		Assert.AreEqual(expectedWillSave, negotiated.SupportsWillSave);
		Assert.AreEqual(expectedWillSaveWaitUntil, negotiated.SupportsWillSaveWaitUntil);
	}

	[TestMethod]
	[DataRow("""{ "diagnosticProvider": { "interFileDependencies": true, "workspaceDiagnostics": true } }""", true, true)]
	[DataRow("""{ "diagnosticProvider": { "interFileDependencies": true, "workspaceDiagnostics": false } }""", true, false)]
	[DataRow("""{ "diagnosticProvider": true }""", true, false)]
	[DataRow("""{ "diagnosticProvider": false }""", false, false)]
	[DataRow("""{ }""", false, false)]
	public void FromInitializeResponse_ReadsTheWorkspaceDiagnosticsOptionOfThePullProvider(string capabilitiesJson, bool expectedPull, bool expectedWorkspace)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(capabilitiesJson),
			requireTextDocumentSynchronization: false
		);

		Assert.AreEqual(expectedPull, negotiated.SupportsPullDiagnostics);
		Assert.AreEqual(expectedWorkspace, negotiated.SupportsWorkspaceDiagnostics);
	}

	[TestMethod]
	public void FromInitializeResponse_ReadsTheFileOperationFiltersAndDropsAFilterWithoutAGlob()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(
				"""
				{ "workspace": { "fileOperations": {
				  "willRename": { "filters": [ { "scheme": "file", "pattern": { "glob": "**/*.lua" } }, { "pattern": { "glob": " " } } ] },
				  "didDelete": { "filters": [ { "pattern": { "glob": "**/*", "matches": "folder" } } ] }
				} } }
				"""
			),

			requireTextDocumentSynchronization: false
		);

		NegotiatedFileOperations operations = negotiated.FileOperations;

		Assert.HasCount(1, operations.WillRename);
		Assert.AreEqual("**/*.lua", operations.WillRename[0].Pattern.Glob);
		Assert.AreEqual("folder", operations.DidDelete[0].Pattern.Matches);
		Assert.IsEmpty(operations.DidRename);
		Assert.IsEmpty(operations.WillCreate);
	}

	[TestMethod]
	public void FromInitializeResponse_WithoutFileOperations_ReadsNone()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response("""{ "textDocumentSync": 2 }"""),
			requireTextDocumentSynchronization: false
		);

		Assert.AreEqual(NegotiatedFileOperations.None, negotiated.FileOperations);
	}

	[TestMethod]
	public void NegotiatedFileOperations_ComparesItsFiltersByContent()
	{
		var filter = new FileOperationFilterPayload(null, new FileOperationPatternPayload("**/*.lua", null, null));

		var first = new NegotiatedFileOperations { WillRename = [filter] };
		var second = new NegotiatedFileOperations { WillRename = [filter] };
		var other = new NegotiatedFileOperations { DidRename = [filter] };

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
		Assert.AreNotEqual(first, other);
		Assert.AreEqual(new NegotiatedServerCapabilities { FileOperations = first }, new NegotiatedServerCapabilities { FileOperations = second });
		Assert.AreNotEqual(new NegotiatedServerCapabilities { FileOperations = first }, new NegotiatedServerCapabilities { FileOperations = other });
	}

	[TestMethod]
	[DataRow("""{ "semanticTokensProvider": { "legend": { "tokenTypes": ["a"], "tokenModifiers": [] }, "full": { "delta": true }, "range": true } }""", true, true, true)]
	[DataRow("""{ "semanticTokensProvider": { "legend": { "tokenTypes": ["a"], "tokenModifiers": [] }, "full": true, "range": { } } }""", true, false, true)]
	[DataRow("""{ "semanticTokensProvider": { "legend": { "tokenTypes": ["a"], "tokenModifiers": [] }, "range": true } }""", false, false, true)]
	[DataRow("""{ "semanticTokensProvider": { "legend": { "tokenTypes": ["a"], "tokenModifiers": [] }, "full": { "delta": false }, "range": false } }""", true, false, false)]
	[DataRow("""{ "semanticTokensProvider": { "legend": { "tokenTypes": ["a"], "tokenModifiers": [] }, "full": false, "range": true } }""", false, false, true)]
	public void FromInitializeResponse_ReadsTheSemanticTokenRequests(string capabilitiesJson, bool expectedFull, bool expectedDelta, bool expectedRange)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(capabilitiesJson),
			requireTextDocumentSynchronization: false
		);

		Assert.AreEqual(expectedFull, negotiated.SupportsSemanticTokensFull);
		Assert.AreEqual(expectedDelta, negotiated.SupportsSemanticTokensDelta);
		Assert.AreEqual(expectedRange, negotiated.SupportsSemanticTokensRange);
	}

	[TestMethod]
	public void FromInitializeResponse_NullResponse_ThrowsNotSupportedException()
	{
		Assert.ThrowsExactly<NotSupportedException>(() =>
			NegotiatedServerCapabilitiesConversion.FromInitializeResponse(null, requireTextDocumentSynchronization: false)
		);
	}

	[TestMethod]
	public void FromInitializeResponse_ResponseWithoutCapabilities_ThrowsNotSupportedException()
	{
		Assert.ThrowsExactly<NotSupportedException>(() =>
			NegotiatedServerCapabilitiesConversion.FromInitializeResponse(new InitializeResponse(), requireTextDocumentSynchronization: false)
		);
	}

	[TestMethod]
	[DataRow("utf-8")]
	[DataRow("utf-32")]
	public void FromInitializeResponse_PositionEncodingOtherThanUtf16_ThrowsNotSupportedException(string encoding)
	{
		Assert.ThrowsExactly<NotSupportedException>(() =>
			NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
				Response($$"""{ "positionEncoding": "{{encoding}}", "textDocumentSync": 1 }"""),
				requireTextDocumentSynchronization: false
			)
		);
	}

	[TestMethod]
	[DataRow("utf-16")]
	[DataRow("UTF-16")]
	public void FromInitializeResponse_Utf16PositionEncoding_IsAccepted(string encoding)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response($$"""{ "positionEncoding": "{{encoding}}", "textDocumentSync": 1 }"""),
			requireTextDocumentSynchronization: true
		);

		Assert.AreEqual(TextDocumentSyncKind.Full, negotiated.TextDocumentSyncKind);
	}

	[TestMethod]
	public void FromInitializeResponse_NoTextSynchronizationWhenRequired_ThrowsNotSupportedException()
	{
		Assert.ThrowsExactly<NotSupportedException>(() =>
			NegotiatedServerCapabilitiesConversion.FromInitializeResponse(Response("{ }"), requireTextDocumentSynchronization: true)
		);
	}

	[TestMethod]
	public void FromInitializeResponse_NoTextSynchronizationWhenNotRequired_ReadsNone()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response("{ }"),
			requireTextDocumentSynchronization: false
		);

		Assert.AreEqual(TextDocumentSyncKind.None, negotiated.TextDocumentSyncKind);
		Assert.IsFalse(negotiated.SupportsHover);
		Assert.IsEmpty(negotiated.SemanticTokenTypes);
	}

	[TestMethod]
	[DataRow("""{ "textDocumentSync": 2 }""", true, false, DisplayName = "A number form asks for the save without the text")]
	[DataRow("""{ "textDocumentSync": { "change": 2, "openClose": true } }""", false, false, DisplayName = "An object without save")]
	[DataRow("""{ "textDocumentSync": { "change": 2, "save": false } }""", false, false, DisplayName = "Declined")]
	[DataRow("""{ "textDocumentSync": { "change": 2, "save": true } }""", true, false, DisplayName = "Asked for as a boolean")]
	[DataRow("""{ "textDocumentSync": { "change": 2, "save": {} } }""", true, false, DisplayName = "Asked for without the text")]
	[DataRow(
		"""{ "textDocumentSync": { "change": 2, "save": { "includeText": false } } }""",
		true,
		false,
		DisplayName = "Asked for with the text left out"
	)]
	[DataRow("""{ "textDocumentSync": { "change": 2, "save": { "includeText": true } } }""", true, true, DisplayName = "Asked for with the text")]
	public void FromInitializeResponse_TheSaveOption_SetsTheSaveFlags(
		string capabilitiesJson,
		bool expectedSupportsDidSave,
		bool expectedIncludesText
	)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(capabilitiesJson),
			requireTextDocumentSynchronization: true
		);

		Assert.AreEqual(TextDocumentSyncKind.Incremental, negotiated.TextDocumentSyncKind);
		Assert.AreEqual(expectedSupportsDidSave, negotiated.SupportsDidSave);
		Assert.AreEqual(expectedIncludesText, negotiated.DidSaveIncludesText);
	}

	[TestMethod]
	[DataRow("""{ "textDocumentSync": 2 }""", true, DisplayName = "A number form that synchronizes documents")]
	[DataRow("""{ "textDocumentSync": 0 }""", false, DisplayName = "The number form of no synchronization")]
	[DataRow("""{ "textDocumentSync": { "change": 2, "openClose": true } }""", true, DisplayName = "An object that asks for the open and close")]
	[DataRow("""{ "textDocumentSync": { "change": 2, "openClose": false } }""", false, DisplayName = "An object that declines the open and close")]
	[DataRow("""{ "textDocumentSync": { "change": 2 } }""", false, DisplayName = "An object that leaves the member out")]
	[DataRow("""{ "textDocumentSync": { "change": 0, "openClose": true } }""", true, DisplayName = "An open and close without changes")]
	[DataRow("{ }", false, DisplayName = "No text synchronization at all reads as the specification's default, None")]
	[DataRow("""{ "textDocumentSync": null }""", false, DisplayName = "A text synchronization of null")]
	[DataRow("""{ "textDocumentSync": 3 }""", false, DisplayName = "A number that is no known kind")]
	public void FromInitializeResponse_TheOpenCloseOption_SetsTheOpenCloseFlag(string capabilitiesJson, bool? expectedOpenClose)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(capabilitiesJson),
			requireTextDocumentSynchronization: false
		);

		Assert.AreEqual<bool?>(expectedOpenClose, negotiated.SupportsDidOpenClose);
	}

	[TestMethod]
	public void FromInitializeResponse_NoTextSynchronization_AsksForNoSave()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response("{ }"),
			requireTextDocumentSynchronization: false
		);

		Assert.IsFalse(negotiated.SupportsDidSave);
		Assert.IsFalse(negotiated.DidSaveIncludesText);
	}

	[TestMethod]
	[DataRow("""{ "textDocumentSync": 2 }""", false, DisplayName = "Not advertised")]
	[DataRow("""{ "textDocumentSync": 2, "foldingRangeProvider": false }""", false, DisplayName = "Declined")]
	[DataRow("""{ "textDocumentSync": 2, "foldingRangeProvider": true }""", true, DisplayName = "Advertised as a boolean")]
	[DataRow(
		"""{ "textDocumentSync": 2, "foldingRangeProvider": { "id": "folding" } }""",
		true,
		DisplayName = "Advertised with registration options"
	)]
	public void FromInitializeResponse_FoldingRangeProvider_SetsTheFlag(string capabilitiesJson, bool expected)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(capabilitiesJson),
			requireTextDocumentSynchronization: true
		);

		Assert.AreEqual(expected, negotiated.SupportsFoldingRanges);
	}

	[TestMethod]
	public void FromInitializeResponse_AdvertisedProviders_SetTheirFlags()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(
				"""
				{
				  "textDocumentSync": 2,
				  "hoverProvider": true,
				  "definitionProvider": true,
				  "documentRangeFormattingProvider": true,
				  "documentOnTypeFormattingProvider": { "firstTriggerCharacter": "}", "moreTriggerCharacter": [";", "}", ""] },
				  "documentHighlightProvider": true,
				  "selectionRangeProvider": true,
				  "documentLinkProvider": { "resolveProvider": true },
				  "inlayHintProvider": { "resolveProvider": true },
				  "inlineCompletionProvider": true,
				  "codeLensProvider": { "resolveProvider": true },
				  "colorProvider": true,
				  "linkedEditingRangeProvider": { "workDoneProgress": true },
				  "inlineValueProvider": true,
				  "callHierarchyProvider": true,
				  "typeHierarchyProvider": { "workDoneProgress": true },
				  "typeDefinitionProvider": true,
				  "declarationProvider": true,
				  "implementationProvider": true,
				  "referencesProvider": true,
				  "renameProvider": true,
				  "documentSymbolProvider": true,
				  "documentFormattingProvider": true,
				  "signatureHelpProvider": { "triggerCharacters": ["("] },
				  "foldingRangeProvider": true,
				  "completionProvider": { "resolveProvider": true },
				  "codeActionProvider": { "resolveProvider": true },
				  "diagnosticProvider": { "interFileDependencies": false, "workspaceDiagnostics": false }
				}
				"""
			),

			requireTextDocumentSynchronization: true
		);

		Assert.AreEqual(TextDocumentSyncKind.Incremental, negotiated.TextDocumentSyncKind);
		Assert.IsTrue(negotiated.SupportsFoldingRanges);
		Assert.IsTrue(negotiated.SupportsHover);
		Assert.IsTrue(negotiated.SupportsDefinition);
		Assert.IsTrue(negotiated.SupportsRangeFormatting);
		Assert.IsTrue(negotiated.SupportsOnTypeFormatting);
		Assert.AreSequenceEqual(["}", ";"], [.. negotiated.OnTypeFormattingTriggerCharacters]);
		Assert.IsTrue(negotiated.SupportsDocumentHighlight);
		Assert.IsTrue(negotiated.SupportsSelectionRange);
		Assert.IsTrue(negotiated.SupportsDocumentLinks);
		Assert.IsTrue(negotiated.SupportsDocumentLinkResolve);
		Assert.IsTrue(negotiated.SupportsInlayHints);
		Assert.IsTrue(negotiated.SupportsInlayHintResolve);
		Assert.IsTrue(negotiated.SupportsInlineCompletion);
		Assert.IsTrue(negotiated.SupportsCodeLenses);
		Assert.IsTrue(negotiated.SupportsCodeLensResolve);
		Assert.IsTrue(negotiated.SupportsDocumentColors);
		Assert.IsTrue(negotiated.SupportsLinkedEditing);
		Assert.IsTrue(negotiated.SupportsInlineValues);
		Assert.IsTrue(negotiated.SupportsCallHierarchy);
		Assert.IsTrue(negotiated.SupportsTypeHierarchy);
		Assert.IsTrue(negotiated.SupportsTypeDefinition);
		Assert.IsTrue(negotiated.SupportsDeclaration);
		Assert.IsTrue(negotiated.SupportsImplementation);
		Assert.IsTrue(negotiated.SupportsReferences);
		Assert.IsTrue(negotiated.SupportsRename);
		Assert.IsTrue(negotiated.SupportsDocumentSymbols);
		Assert.IsTrue(negotiated.SupportsFormatting);
		Assert.IsTrue(negotiated.SupportsSignatureHelp);
		Assert.IsTrue(negotiated.SupportsCompletion);
		Assert.IsTrue(negotiated.SupportsCompletionResolve);
		Assert.IsTrue(negotiated.SupportsCodeActions);
		Assert.IsTrue(negotiated.SupportsCodeActionResolve);
		Assert.IsTrue(negotiated.SupportsPullDiagnostics);
	}

	[TestMethod]
	[DataRow("""{ "textDocumentSync": 2 }""", false, false, DisplayName = "Not advertised")]
	[DataRow("""{ "textDocumentSync": 2, "renameProvider": false }""", false, false, DisplayName = "Declined")]
	[DataRow("""{ "textDocumentSync": 2, "renameProvider": true }""", true, false, DisplayName = "Advertised as a boolean")]
	[DataRow("""{ "textDocumentSync": 2, "renameProvider": {} }""", true, false, DisplayName = "Advertised without prepare")]
	[DataRow("""{ "textDocumentSync": 2, "renameProvider": { "prepareProvider": false } }""", true, false, DisplayName = "Prepare declined")]
	[DataRow("""{ "textDocumentSync": 2, "renameProvider": { "prepareProvider": true } }""", true, true, DisplayName = "Advertised with prepare")]
	public void FromInitializeResponse_RenameProvider_SetsTheRenameAndThePrepareFlags(string capabilities, bool expectedRename, bool expectedPrepare)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(capabilities),
			requireTextDocumentSynchronization: true
		);

		Assert.AreEqual(expectedRename, negotiated.SupportsRename);
		Assert.AreEqual(expectedPrepare, negotiated.SupportsPrepareRename);
	}

	[TestMethod]
	public void FromInitializeResponse_CodeActionProviderWithKinds_ReportsTheKinds()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response("""{ "textDocumentSync": 2, "codeActionProvider": { "codeActionKinds": ["quickfix", "refactor"] } }"""),
			requireTextDocumentSynchronization: true
		);

		Assert.IsTrue(negotiated.SupportsCodeActions);
		Assert.AreSequenceEqual(["quickfix", "refactor"], negotiated.CodeActionKinds);
	}

	[TestMethod]
	public void FromInitializeResponse_CodeActionProviderWithoutKinds_ReportsNone()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response("""{ "textDocumentSync": 2, "codeActionProvider": true }"""),
			requireTextDocumentSynchronization: true
		);

		Assert.IsEmpty(negotiated.CodeActionKinds);
	}

	[TestMethod]
	[DataRow("""{ "textDocumentSync": 2 }""", false, false, DisplayName = "Not advertised")]
	[DataRow("""{ "textDocumentSync": 2, "workspaceSymbolProvider": false }""", false, false, DisplayName = "Declined")]
	[DataRow("""{ "textDocumentSync": 2, "workspaceSymbolProvider": true }""", true, false, DisplayName = "Advertised as a boolean")]
	[DataRow("""{ "textDocumentSync": 2, "workspaceSymbolProvider": {} }""", true, false, DisplayName = "Advertised without resolve")]
	[DataRow(
		"""{ "textDocumentSync": 2, "workspaceSymbolProvider": { "resolveProvider": true } }""",
		true,
		true,
		DisplayName = "Advertised with resolve"
	)]
	public void FromInitializeResponse_WorkspaceSymbolProvider_SetsTheSymbolAndTheResolveFlags(
		string capabilities,
		bool expectedSymbols,
		bool expectedResolve
	)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(capabilities),
			requireTextDocumentSynchronization: true
		);

		Assert.AreEqual(expectedSymbols, negotiated.SupportsWorkspaceSymbols);
		Assert.AreEqual(expectedResolve, negotiated.SupportsWorkspaceSymbolResolve);
	}

	[TestMethod]
	public void FromInitializeResponse_TriggerCharacters_AreReadAndAMalformedEntryIsSkipped()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(
				"""
				{
				  "textDocumentSync": 1,
				  "completionProvider": { "triggerCharacters": [".", ":", 7] },
				  "signatureHelpProvider": { "triggerCharacters": ["(", ","], "retriggerCharacters": [")"] }
				}
				"""
			),

			requireTextDocumentSynchronization: true
		);

		Assert.AreSequenceEqual([".", ":"], [.. negotiated.CompletionTriggerCharacters]);
		Assert.AreSequenceEqual(["(", ","], [.. negotiated.SignatureHelpTriggerCharacters]);
		Assert.AreSequenceEqual([")"], [.. negotiated.SignatureHelpRetriggerCharacters]);
	}

	[TestMethod]
	public void FromInitializeResponse_ExecuteCommandProvider_ListsTheCommandsAndSkipsAMalformedEntry()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response("""{ "textDocumentSync": 1, "executeCommandProvider": { "commands": ["lua.setConfig", 7, "lua.solve"] } }"""),
			requireTextDocumentSynchronization: true
		);

		Assert.AreSequenceEqual(["lua.setConfig", "lua.solve"], [.. negotiated.ExecuteCommands]);
	}

	[TestMethod]
	[DataRow("{ }")]
	[DataRow("""{ "executeCommandProvider": { } }""")]
	public void FromInitializeResponse_WithoutExecuteCommands_ListsNone(string extraMembers)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(extraMembers),
			requireTextDocumentSynchronization: false
		);

		Assert.IsEmpty(negotiated.ExecuteCommands);
	}

	[TestMethod]
	[DataRow("true")]
	[DataRow("{ }")]
	public void FromInitializeResponse_SignatureHelpWithoutCharacters_IsSupportedWithEmptyLists(string signatureHelpProvider)
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response($$"""{ "textDocumentSync": 1, "signatureHelpProvider": {{signatureHelpProvider}} }"""),
			requireTextDocumentSynchronization: true
		);

		Assert.IsTrue(negotiated.SupportsSignatureHelp);
		Assert.IsEmpty(negotiated.SignatureHelpTriggerCharacters);
		Assert.IsEmpty(negotiated.CompletionTriggerCharacters);
	}

	[TestMethod]
	public void FromInitializeResponse_UnadvertisedProviders_ReadFalse()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response("""{ "textDocumentSync": 1, "completionProvider": { }, "hoverProvider": false }"""),
			requireTextDocumentSynchronization: true
		);

		Assert.IsFalse(negotiated.SupportsCompletionResolve);
		Assert.IsFalse(negotiated.SupportsHover);
		Assert.IsFalse(negotiated.SupportsCodeActions);
		Assert.IsFalse(negotiated.SupportsSemanticTokensFull);
	}

	[TestMethod]
	public void FromInitializeResponse_SemanticTokensProvider_ReadsTheLegendAndTheFullFlag()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response(
				"""
				{
				  "textDocumentSync": 1,
				  "semanticTokensProvider": { "legend": { "tokenTypes": ["variable", "function"], "tokenModifiers": ["static"] }, "full": true }
				}
				"""
			),

			requireTextDocumentSynchronization: true
		);

		Assert.IsTrue(negotiated.SupportsSemanticTokensFull);
		Assert.AreSequenceEqual(["variable", "function"], [.. negotiated.SemanticTokenTypes]);
		Assert.AreSequenceEqual(["static"], [.. negotiated.SemanticTokenModifiers]);
	}

	[TestMethod]
	public void FromInitializeResponse_SemanticTokensProviderWithoutLegend_LeavesTheLegendEmpty()
	{
		NegotiatedServerCapabilities negotiated = NegotiatedServerCapabilitiesConversion.FromInitializeResponse(
			Response("""{ "textDocumentSync": 1, "semanticTokensProvider": { "full": { } } }"""),
			requireTextDocumentSynchronization: true
		);

		Assert.IsTrue(negotiated.SupportsSemanticTokensFull);
		Assert.IsEmpty(negotiated.SemanticTokenTypes);
		Assert.IsEmpty(negotiated.SemanticTokenModifiers);
	}
}
