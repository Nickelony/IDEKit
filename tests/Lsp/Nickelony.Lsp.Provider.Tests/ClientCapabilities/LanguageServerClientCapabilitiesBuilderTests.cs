using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class LanguageServerClientCapabilitiesBuilderTests
{
	private static JsonElement Build(LanguageServerClientCapabilitiesOptions options, LanguageServerFeatureProviderOptions? providerOptions = null) =>
		JsonSerializer.SerializeToElement(LanguageServerClientCapabilitiesBuilder.Build(options, providerOptions));

	private static string?[] Strings(JsonElement array) => [.. array.EnumerateArray().Select(entry => entry.GetString())];

	[TestMethod]
	public void Create_NullOptions_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LanguageServerClientCapabilitiesBuilder.Build(null!));

	[TestMethod]
	public void Create_WithoutProviderOptions_BuildsWhatTheDefaultProviderOptionsBuild()
	{
		JsonElement withoutOptions = Build(LanguageServerClientCapabilitiesOptions.Default);
		JsonElement withDefaultOptions = Build(LanguageServerClientCapabilitiesOptions.Default, LanguageServerFeatureProviderOptions.Default);

		Assert.AreEqual(withDefaultOptions.GetRawText(), withoutOptions.GetRawText());
		Assert.IsFalse(withoutOptions.GetProperty("workspace").TryGetProperty("workspaceEdit", out _));
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseInlayHintsWithResolveAndRefresh()
	{
		JsonElement capabilities = Build(LanguageServerClientCapabilitiesOptions.Default);

		Assert.IsTrue(capabilities.GetProperty("workspace").GetProperty("inlayHint").GetProperty("refreshSupport").GetBoolean());

		string?[] properties = Strings(
			capabilities.GetProperty("textDocument").GetProperty("inlayHint").GetProperty("resolveSupport").GetProperty("properties")
		);

		Assert.AreSequenceEqual(
			["tooltip", "textEdits", "label.tooltip", "label.location", "label.command"],
			properties,
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);
	}

	[TestMethod]
	public void Create_DefaultOptions_DeclareTheWatchedFilesTheProviderServicesWithRelativePatterns()
	{
		JsonElement watched = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("workspace").GetProperty("didChangeWatchedFiles");

		Assert.IsFalse(watched.GetProperty("dynamicRegistration").GetBoolean());
		Assert.IsTrue(watched.GetProperty("relativePatternSupport").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseCodeLensesWithRefresh()
	{
		JsonElement capabilities = Build(LanguageServerClientCapabilitiesOptions.Default);

		Assert.IsTrue(capabilities.GetProperty("workspace").GetProperty("codeLens").GetProperty("refreshSupport").GetBoolean());
		Assert.IsFalse(capabilities.GetProperty("textDocument").GetProperty("codeLens").GetProperty("dynamicRegistration").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseInlineValuesWithRefresh()
	{
		JsonElement capabilities = Build(LanguageServerClientCapabilitiesOptions.Default);

		Assert.IsTrue(capabilities.GetProperty("workspace").GetProperty("inlineValue").GetProperty("refreshSupport").GetBoolean());
		Assert.IsFalse(capabilities.GetProperty("textDocument").GetProperty("inlineValue").GetProperty("dynamicRegistration").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseTheDeprecatedTagOfWorkspaceSymbols()
	{
		JsonElement symbol = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("workspace").GetProperty("symbol");
		Assert.AreEqual(1, symbol.GetProperty("tagSupport").GetProperty("valueSet")[0].GetInt32());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseTheCallAndTypeHierarchyWithoutDynamicRegistration()
	{
		JsonElement textDocument = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("textDocument");

		Assert.IsFalse(textDocument.GetProperty("callHierarchy").GetProperty("dynamicRegistration").GetBoolean());
		Assert.IsFalse(textDocument.GetProperty("typeHierarchy").GetProperty("dynamicRegistration").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseInlineCompletionWithoutDynamicRegistration()
	{
		JsonElement capabilities = Build(LanguageServerClientCapabilitiesOptions.Default);
		Assert.IsFalse(capabilities.GetProperty("textDocument").GetProperty("inlineCompletion").GetProperty("dynamicRegistration").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseTheColorProvider()
	{
		JsonElement capabilities = Build(LanguageServerClientCapabilitiesOptions.Default);
		Assert.IsFalse(capabilities.GetProperty("textDocument").GetProperty("colorProvider").GetProperty("dynamicRegistration").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseLinkedEditingRanges()
	{
		JsonElement capabilities = Build(LanguageServerClientCapabilitiesOptions.Default);
		Assert.IsFalse(capabilities.GetProperty("textDocument").GetProperty("linkedEditingRange").GetProperty("dynamicRegistration").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseTheSharedBaselineOnly()
	{
		JsonElement capabilities = Build(LanguageServerClientCapabilitiesOptions.Default);
		JsonElement workspace = capabilities.GetProperty("workspace");
		JsonElement textDocument = capabilities.GetProperty("textDocument");

		Assert.IsTrue(textDocument.GetProperty("completion").GetProperty("completionItem").GetProperty("snippetSupport").GetBoolean());
		Assert.IsTrue(workspace.GetProperty("semanticTokens").GetProperty("refreshSupport").GetBoolean());
		Assert.IsTrue(textDocument.GetProperty("publishDiagnostics").GetProperty("versionSupport").GetBoolean());

		JsonElement kinds = textDocument
			.GetProperty("codeAction")
			.GetProperty("codeActionLiteralSupport")
			.GetProperty("codeActionKind")
			.GetProperty("valueSet");

		Assert.AreEqual(0, kinds.GetArrayLength());
		Assert.IsFalse(textDocument.TryGetProperty("diagnostic", out _));
		Assert.IsFalse(workspace.TryGetProperty("diagnostics", out _));
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseWorkspaceConfigurationAndFolders()
	{
		JsonElement workspace = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("workspace");

		// The server reads its options through workspace/configuration, and the provider tells it the roots as workspace folders.
		Assert.IsTrue(workspace.GetProperty("configuration").GetBoolean());
		Assert.IsTrue(workspace.GetProperty("workspaceFolders").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseRangeAndDeltaSemanticTokenRequests()
	{
		JsonElement requests = Build(LanguageServerClientCapabilitiesOptions.Default)
			.GetProperty("textDocument")
			.GetProperty("semanticTokens")
			.GetProperty("requests");

		// The provider asks for the visible range first and for the whole document as a delta of the set it holds.
		Assert.IsTrue(requests.GetProperty("full").GetProperty("delta").GetBoolean());
		Assert.IsTrue(requests.GetProperty("range").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseSignatureHelpParameterLabelOffsetsAndNoActiveParameter()
	{
		JsonElement signatureInformation = Build(LanguageServerClientCapabilitiesOptions.Default)
			.GetProperty("textDocument")
			.GetProperty("signatureHelp")
			.GetProperty("signatureInformation");

		// Label-offset support is the precondition for the offset-pair parameter labels, and an explicit null activeParameter in the request
		// context is valid only when the client declares that it supports none.
		Assert.IsTrue(signatureInformation.GetProperty("parameterInformation").GetProperty("labelOffsetSupport").GetBoolean());
		Assert.IsTrue(signatureInformation.GetProperty("noActiveParameterSupport").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseTheCompletionItemFormsTheParserConsumes()
	{
		JsonElement completion = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("textDocument").GetProperty("completion");
		JsonElement completionItem = completion.GetProperty("completionItem");

		// Every advertised completion capability is a form the completion parser consumes end to end, so a capability-respecting server may use it.
		Assert.IsTrue(completionItem.GetProperty("commitCharactersSupport").GetBoolean());
		Assert.IsTrue(completionItem.GetProperty("preselectSupport").GetBoolean());
		Assert.IsTrue(completionItem.GetProperty("insertReplaceSupport").GetBoolean());
		Assert.IsTrue(completionItem.GetProperty("labelDetailsSupport").GetBoolean());

		int[] tags = [.. completionItem.GetProperty("tagSupport").GetProperty("valueSet").EnumerateArray().Select(tag => tag.GetInt32())];

		Assert.AreSequenceEqual([(int)CompletionItemTag.Deprecated], tags);

		// Both insert-text modes are honored by the editor bindings, and an item that names none is adjusted.
		int[] insertTextModes =
		[
			.. completionItem.GetProperty("insertTextModeSupport").GetProperty("valueSet").EnumerateArray().Select(mode => mode.GetInt32()),
		];

		Assert.AreSequenceEqual([(int)Protocol.InsertTextMode.AsIs, (int)Protocol.InsertTextMode.AdjustIndentation], insertTextModes);
		Assert.AreEqual((int)Protocol.InsertTextMode.AdjustIndentation, completion.GetProperty("insertTextMode").GetInt32());

		string?[] resolveProperties = Strings(completionItem.GetProperty("resolveSupport").GetProperty("properties"));

		Assert.AreSequenceEqual(["detail", "documentation", "additionalTextEdits"], resolveProperties);

		// The advertised list defaults are exactly the ones the response converter resolves onto items.
		Assert.AreSequenceEqual(
			["commitCharacters", "editRange", "insertTextFormat", "insertTextMode", "data"],
			Strings(completion.GetProperty("completionList").GetProperty("itemDefaults"))
		);
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseLiteralCodeActionsAndOmitWorkspaceEditDocumentChanges()
	{
		JsonElement capabilities = Build(LanguageServerClientCapabilitiesOptions.Default);
		JsonElement codeAction = capabilities.GetProperty("textDocument").GetProperty("codeAction");

		// The provider consumes literal CodeAction objects, so the client advertises the literal form; without it a server may answer with bare
		// commands that carry no title or kind.
		Assert.IsTrue(codeAction.TryGetProperty("codeActionLiteralSupport", out _));
		Assert.IsTrue(codeAction.GetProperty("isPreferredSupport").GetBoolean());

		// documentChanges stays unadvertised because it can carry resource operations the shared workspace-edit model cannot represent; the
		// parser still accepts the versioned text-edit form defensively when a server sends it anyway.
		Assert.IsFalse(capabilities.GetProperty("workspace").TryGetProperty("workspaceEdit", out _));
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseDidSaveAndTheWillSavePair()
	{
		JsonElement synchronization = Build(LanguageServerClientCapabilitiesOptions.Default)
			.GetProperty("textDocument")
			.GetProperty("synchronization");

		Assert.IsFalse(synchronization.GetProperty("dynamicRegistration").GetBoolean());
		Assert.IsTrue(synchronization.GetProperty("didSave").GetBoolean());
		Assert.IsTrue(synchronization.GetProperty("willSave").GetBoolean());
		Assert.IsTrue(synchronization.GetProperty("willSaveWaitUntil").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseCodeActionDataAndResolveOfEditAndCommand()
	{
		JsonElement codeAction = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("textDocument").GetProperty("codeAction");

		Assert.IsTrue(codeAction.GetProperty("dataSupport").GetBoolean());
		Assert.AreSequenceEqual(["edit", "command"], Strings(codeAction.GetProperty("resolveSupport").GetProperty("properties")));
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseWorkspaceSymbolsWithEveryMappedKindAndTheRangeResolve()
	{
		JsonElement symbol = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("workspace").GetProperty("symbol");

		Assert.IsFalse(symbol.GetProperty("dynamicRegistration").GetBoolean());

		Assert.AreSequenceEqual(
			[.. Enumerable.Range(1, 26)],
			[.. symbol.GetProperty("symbolKind").GetProperty("valueSet").EnumerateArray().Select(kind => kind.GetInt32())]
		);

		Assert.AreSequenceEqual(["location.range"], Strings(symbol.GetProperty("resolveSupport").GetProperty("properties")));
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseDocumentSymbolsWithTheHierarchyAndEveryMappedKind()
	{
		JsonElement documentSymbol = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("textDocument").GetProperty("documentSymbol");

		Assert.IsTrue(documentSymbol.GetProperty("hierarchicalDocumentSymbolSupport").GetBoolean());

		Assert.AreSequenceEqual(
			[.. Enumerable.Range(1, 26)],
			[.. documentSymbol.GetProperty("symbolKind").GetProperty("valueSet").EnumerateArray().Select(kind => kind.GetInt32())]
		);
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertiseWholeLineFoldingWithTheMappedKindsAndTheCollapsedText()
	{
		JsonElement foldingRange = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("textDocument").GetProperty("foldingRange");

		// The folding margin folds whole lines, so the server leaves the character members out.
		Assert.IsTrue(foldingRange.GetProperty("lineFoldingOnly").GetBoolean());
		Assert.IsFalse(foldingRange.GetProperty("dynamicRegistration").GetBoolean());
		Assert.AreSequenceEqual(["comment", "imports", "region"], Strings(foldingRange.GetProperty("foldingRangeKind").GetProperty("valueSet")));
		Assert.IsTrue(foldingRange.GetProperty("foldingRange").GetProperty("collapsedText").GetBoolean());
	}

	[TestMethod]
	public void Create_DefaultOptions_AdvertisePrepareRenameWithTheDefaultBehaviorAnswer()
	{
		JsonElement rename = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("textDocument").GetProperty("rename");

		Assert.IsTrue(rename.GetProperty("prepareSupport").GetBoolean());
		Assert.AreEqual(1, rename.GetProperty("prepareSupportDefaultBehavior").GetInt32());
	}

	[TestMethod]
	public void Create_DefaultOptions_PinTheSharedSemanticTokenLegend()
	{
		JsonElement semanticTokens = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("textDocument").GetProperty("semanticTokens");

		string?[] legend = Strings(semanticTokens.GetProperty("tokenTypes"));

		// The legend mirrors the shared LSP 3.17 + 3.18 vocabulary; the exact list is pinned so a
		// dropped entry cannot silently degrade token colors.
		string?[] expectedLegend =
		[
			"namespace",
			"type",
			"class",
			"enum",
			"interface",
			"struct",
			"typeParameter",
			"parameter",
			"variable",
			"property",
			"enumMember",
			"event",
			"function",
			"method",
			"macro",
			"keyword",
			"modifier",
			"comment",
			"string",
			"number",
			"regexp",
			"operator",
			"decorator",
			"label",
		];

		Assert.AreSequenceEqual(expectedLegend, legend);
		Assert.AreAllDistinct(legend);

		string?[] modifiers = Strings(semanticTokens.GetProperty("tokenModifiers"));

		string?[] expectedModifiers =
		[
			"declaration",
			"definition",
			"readonly",
			"static",
			"deprecated",
			"abstract",
			"async",
			"modification",
			"documentation",
			"defaultLibrary",
		];

		Assert.AreSequenceEqual(expectedModifiers, modifiers);
		Assert.AreAllDistinct(modifiers);
	}

	[TestMethod]
	public void Create_CodeActionKinds_ArePublishedInCallerOrder()
	{
		JsonElement capabilities = Build(new LanguageServerClientCapabilitiesOptions { CodeActionKinds = ["", "quickfix", "refactor.extract"] });

		JsonElement kinds = capabilities
			.GetProperty("textDocument")
			.GetProperty("codeAction")
			.GetProperty("codeActionLiteralSupport")
			.GetProperty("codeActionKind")
			.GetProperty("valueSet");

		Assert.AreSequenceEqual(["", "quickfix", "refactor.extract"], Strings(kinds));
	}

	[TestMethod]
	public void Create_PullDiagnostics_AddsThePullCapabilityAndItsWorkspaceRefresh()
	{
		JsonElement capabilities = Build(new LanguageServerClientCapabilitiesOptions { SupportsPullDiagnostics = true });

		Assert.IsTrue(capabilities.GetProperty("workspace").GetProperty("diagnostics").GetProperty("refreshSupport").GetBoolean());
		Assert.IsFalse(capabilities.GetProperty("textDocument").GetProperty("diagnostic").GetProperty("dynamicRegistration").GetBoolean());
		Assert.IsTrue(capabilities.GetProperty("textDocument").GetProperty("diagnostic").GetProperty("relatedDocumentSupport").GetBoolean());
	}

	[TestMethod]
	public void Create_PublishDiagnostics_AdvertisesTheTagsTheRelatedLocationsAndTheCodeLink()
	{
		JsonElement capability = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("textDocument").GetProperty("publishDiagnostics");

		AssertDiagnosticDetail(capability);
		Assert.IsTrue(capability.GetProperty("versionSupport").GetBoolean());
	}

	[TestMethod]
	public void Create_PullDiagnostics_AdvertisesTheTagsTheRelatedLocationsAndTheCodeLink()
	{
		JsonElement capability = Build(new LanguageServerClientCapabilitiesOptions { SupportsPullDiagnostics = true })
			.GetProperty("textDocument")
			.GetProperty("diagnostic");

		AssertDiagnosticDetail(capability);
	}

	private static void AssertDiagnosticDetail(JsonElement capability)
	{
		Assert.IsTrue(capability.GetProperty("relatedInformation").GetBoolean());
		Assert.IsTrue(capability.GetProperty("codeDescriptionSupport").GetBoolean());

		Assert.AreSequenceEqual(
			[1, 2],
			[.. capability.GetProperty("tagSupport").GetProperty("valueSet").EnumerateArray().Select(tag => tag.GetInt32())]
		);
	}

	[TestMethod]
	public void Create_ExtraSemanticTokenModifiers_FollowTheSharedModifiers()
	{
		string?[] shared = Strings(
			Build(LanguageServerClientCapabilitiesOptions.Default)
				.GetProperty("textDocument")
				.GetProperty("semanticTokens")
				.GetProperty("tokenModifiers")
		);

		JsonElement capabilities = Build(new LanguageServerClientCapabilitiesOptions { ExtraSemanticTokenModifiers = ["global", "special"] });
		string?[] modifiers = Strings(capabilities.GetProperty("textDocument").GetProperty("semanticTokens").GetProperty("tokenModifiers"));

		Assert.AreSequenceEqual([.. shared, "global", "special"], modifiers);
	}

	[TestMethod]
	public void Create_ForAHostThatAppliesResourceOperations_AdvertisesTheOperationsAndAbortHandling()
	{
		JsonElement capabilities = Build(
			LanguageServerClientCapabilitiesOptions.Default,
			new LanguageServerFeatureProviderOptions { ApplyResourceOperations = true }
		);

		JsonElement workspaceEdit = capabilities.GetProperty("workspace").GetProperty("workspaceEdit");

		Assert.IsTrue(workspaceEdit.GetProperty("documentChanges").GetBoolean());
		Assert.AreSequenceEqual(["create", "rename", "delete"], Strings(workspaceEdit.GetProperty("resourceOperations")));
		Assert.AreEqual("abort", workspaceEdit.GetProperty("failureHandling").GetString());
	}

	[TestMethod]
	public void Create_ForAHostThatDoesNotApplyResourceOperations_AdvertisesNoWorkspaceEdit()
	{
		JsonElement capabilities = Build(LanguageServerClientCapabilitiesOptions.Default);
		Assert.IsFalse(capabilities.GetProperty("workspace").TryGetProperty("workspaceEdit", out _));
	}

	[TestMethod]
	public void Create_ForAHostThatConfirmsAnnotatedEdits_DeclaresDocumentChangesAndGroupedChangeAnnotations()
	{
		JsonElement capabilities = Build(
			LanguageServerClientCapabilitiesOptions.Default,
			new LanguageServerFeatureProviderOptions { ConfirmAnnotatedEdits = true }
		);

		JsonElement workspaceEdit = capabilities.GetProperty("workspace").GetProperty("workspaceEdit");

		Assert.IsTrue(workspaceEdit.GetProperty("documentChanges").GetBoolean());
		Assert.IsTrue(workspaceEdit.GetProperty("changeAnnotationSupport").GetProperty("groupsOnLabel").GetBoolean());
		Assert.IsFalse(workspaceEdit.TryGetProperty("resourceOperations", out _));
	}

	[TestMethod]
	public void Create_ForAHostThatAlsoAppliesResourceOperations_KeepsBothDeclarationsInOneWorkspaceEdit()
	{
		JsonElement workspaceEdit = Build(
				LanguageServerClientCapabilitiesOptions.Default,
				new LanguageServerFeatureProviderOptions { ApplyResourceOperations = true, ConfirmAnnotatedEdits = true }
			)
			.GetProperty("workspace")
			.GetProperty("workspaceEdit");

		Assert.AreSequenceEqual(["create", "rename", "delete"], Strings(workspaceEdit.GetProperty("resourceOperations")));
		Assert.IsTrue(workspaceEdit.GetProperty("changeAnnotationSupport").GetProperty("groupsOnLabel").GetBoolean());
	}

	[TestMethod]
	public void Create_ForAHostThatSuppliesNoConfirmation_AdvertisesNoChangeAnnotation()
	{
		JsonElement plain = Build(LanguageServerClientCapabilitiesOptions.Default).GetProperty("workspace");

		JsonElement applying = Build(
				LanguageServerClientCapabilitiesOptions.Default,
				new LanguageServerFeatureProviderOptions { ApplyResourceOperations = true }
			)
			.GetProperty("workspace")
			.GetProperty("workspaceEdit");

		Assert.IsFalse(plain.TryGetProperty("workspaceEdit", out _));
		Assert.IsFalse(applying.TryGetProperty("changeAnnotationSupport", out _));
	}

	[TestMethod]
	public void Create_ReturnsAFreshPayloadEachCall()
	{
		JsonObject first = LanguageServerClientCapabilitiesBuilder.Build(LanguageServerClientCapabilitiesOptions.Default);
		first["workspace"] = null;

		JsonObject second = LanguageServerClientCapabilitiesBuilder.Build(LanguageServerClientCapabilitiesOptions.Default);

		Assert.IsNotNull(second["workspace"]);
	}
}
