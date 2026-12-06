using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Builds the client-capabilities payload for the initialize request, shared by the language packages.
/// </summary>
/// <remarks>
/// The advertised set is bounded by what the shared provider framework consumes end to end:
/// every capability maps to a payload the framework parses and surfaces. A language supplies only its deltas
/// through <see cref="LanguageServerClientCapabilitiesOptions"/> on its profile, and the provider builds the payload
/// for the client it creates.
/// </remarks>
public static class LanguageServerClientCapabilitiesBuilder
{
	// The advertised token types mirror the shared LSP semantic-token vocabulary, built from the token model in
	// Nickelony.CodeKit.LanguageFeatures so the legend cannot drift from it.
	private static readonly string[] s_supportedSemanticTokenTypes =
	[
		SemanticTokenTypes.Namespace,
		SemanticTokenTypes.Type,
		SemanticTokenTypes.Class,
		SemanticTokenTypes.Enum,
		SemanticTokenTypes.Interface,
		SemanticTokenTypes.Struct,
		SemanticTokenTypes.TypeParameter,
		SemanticTokenTypes.Parameter,
		SemanticTokenTypes.Variable,
		SemanticTokenTypes.Property,
		SemanticTokenTypes.EnumMember,
		SemanticTokenTypes.Event,
		SemanticTokenTypes.Function,
		SemanticTokenTypes.Method,
		SemanticTokenTypes.Macro,
		SemanticTokenTypes.Keyword,
		SemanticTokenTypes.Modifier,
		SemanticTokenTypes.Comment,
		SemanticTokenTypes.String,
		SemanticTokenTypes.Number,
		SemanticTokenTypes.Regexp,
		SemanticTokenTypes.Operator,
		SemanticTokenTypes.Decorator,
		SemanticTokenTypes.Label,
	];

	private static readonly string[] s_supportedSemanticTokenModifiers =
	[
		SemanticTokenModifiers.Declaration,
		SemanticTokenModifiers.Definition,
		SemanticTokenModifiers.Readonly,
		SemanticTokenModifiers.Static,
		SemanticTokenModifiers.Deprecated,
		SemanticTokenModifiers.Abstract,
		SemanticTokenModifiers.Async,
		SemanticTokenModifiers.Modification,
		SemanticTokenModifiers.Documentation,
		SemanticTokenModifiers.DefaultLibrary,
	];

	/// <summary>Builds the capabilities payload for the initialize request.</summary>
	/// <param name="options">The per-language deltas.</param>
	/// <param name="providerOptions">
	/// The options of the host, or <see langword="null"/> for <see cref="LanguageServerFeatureProviderOptions.Default"/>.
	/// </param>
	/// <returns>The capabilities payload.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The payload omits <c>workspace.workspaceEdit</c> unless
	/// <see cref="LanguageServerFeatureProviderOptions.ApplyResourceOperations"/>
	/// or <see cref="LanguageServerFeatureProviderOptions.ConfirmAnnotatedEdits"/> is set, so a server keeps the simple
	/// changes form and sends no file operation and no annotation. With <c>ApplyResourceOperations</c>,
	/// the payload declares <c>documentChanges</c>, create,
	/// rename and delete, and the <c>abort</c> failure handling. With <c>ConfirmAnnotatedEdits</c>,
	/// it declares <c>documentChanges</c> and <c>changeAnnotationSupport</c> with <c>groupsOnLabel</c>.
	/// The host decides whether it applies such an edit and a language cannot, so both settings come from
	/// <paramref name="providerOptions"/> and not from <paramref name="options"/>.
	/// </remarks>
	public static JsonObject Build(LanguageServerClientCapabilitiesOptions options, LanguageServerFeatureProviderOptions? providerOptions = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		providerOptions ??= LanguageServerFeatureProviderOptions.Default;

		JsonObject workspace = new()
		{
			["workspaceFolders"] = true,
			["configuration"] = true,
			["didChangeWatchedFiles"] = new JsonObject { ["dynamicRegistration"] = false, ["relativePatternSupport"] = true },

			// A host that creates, renames or deletes a file asks the server for its edit first and tells it afterwards.
			["fileOperations"] = new JsonObject
			{
				["dynamicRegistration"] = false,
				["didCreate"] = true,
				["willCreate"] = true,
				["didRename"] = true,
				["willRename"] = true,
				["didDelete"] = true,
				["willDelete"] = true,
			},

			// The server sends workspace/semanticTokens/refresh when a change invalidates cached token colors.
			// The flag is required: without it the server never sends that refresh, and cached colors stay stale after a configuration change.
			["semanticTokens"] = new JsonObject { ["refreshSupport"] = true },
			// The server sends workspace/inlayHint/refresh when a change in the project makes the hints on show stale.
			["inlayHint"] = new JsonObject { ["refreshSupport"] = true },
			// The server sends workspace/codeLens/refresh when a change in the project makes the lenses on show stale.
			["codeLens"] = new JsonObject { ["refreshSupport"] = true },
			// The server sends workspace/inlineValue/refresh when a change in the debugger or the project makes the values on show stale.
			["inlineValue"] = new JsonObject { ["refreshSupport"] = true },

			// The provider maps every symbol kind the protocol defines, and a server that lists a symbol without its range answers it
			// through workspaceSymbol/resolve.
			["symbol"] = new JsonObject
			{
				["dynamicRegistration"] = false,
				["symbolKind"] = new JsonObject { ["valueSet"] = SupportedSymbolKinds() },
				["resolveSupport"] = new JsonObject { ["properties"] = new JsonArray("location.range") },
				// The quick pick draws a deprecated symbol struck through, so a server sends the tag instead of leaving it out.
				["tagSupport"] = new JsonObject { ["valueSet"] = new JsonArray((int)SymbolTag.Deprecated) },
			},
		};

		JsonObject textDocument = new()
		{
			// The provider sends textDocument/didSave to a server that asks for it, and a host that reports a save in progress gets the willSave
			// notification and the willSaveWaitUntil request sent to a server that asks for them.
			["synchronization"] = new JsonObject
			{
				["dynamicRegistration"] = false,
				["didSave"] = true,
				["willSave"] = true,
				["willSaveWaitUntil"] = true,
			},

			["completion"] = new JsonObject
			{
				["contextSupport"] = true,
				// The editor bindings indent the continuation lines of a multi-line insertion unless an item asks for its text as sent, so the
				// default mode is the adjusting one.
				["insertTextMode"] = (int)InsertTextMode.AdjustIndentation,

				// Every advertised completion-item capability is consumed by the completion parser: the
				// deprecated tag, preselection, commit characters, insert/replace edits, label details, the insert-text modes, and the resolve
				// properties a resolved item merges.
				["completionItem"] = new JsonObject
				{
					["snippetSupport"] = true,
					["commitCharactersSupport"] = true,
					["documentationFormat"] = new JsonArray("markdown", "plaintext"),
					["preselectSupport"] = true,
					["insertReplaceSupport"] = true,
					["labelDetailsSupport"] = true,

					["insertTextModeSupport"] = new JsonObject
					{
						["valueSet"] = new JsonArray((int)InsertTextMode.AsIs, (int)InsertTextMode.AdjustIndentation),
					},

					["tagSupport"] = new JsonObject { ["valueSet"] = new JsonArray((int)CompletionItemTag.Deprecated) },
					["resolveSupport"] = new JsonObject { ["properties"] = new JsonArray("detail", "documentation", "additionalTextEdits") },
				},

				// The response converter resolves exactly these list defaults onto items that omit them.
				["completionList"] = new JsonObject
				{
					["itemDefaults"] = new JsonArray("commitCharacters", "editRange", "insertTextFormat", "insertTextMode", "data"),
				},
			},

			["hover"] = new JsonObject { ["contentFormat"] = new JsonArray("markdown", "plaintext") },
			["definition"] = new JsonObject { ["linkSupport"] = true },
			// The type definition, declaration and implementation requests return the locations of a definition, which the provider reads alike.
			["typeDefinition"] = new JsonObject { ["linkSupport"] = true },
			["declaration"] = new JsonObject { ["linkSupport"] = true },
			["implementation"] = new JsonObject { ["linkSupport"] = true },

			// The provider consumes the hierarchical DocumentSymbol shape, so the server may skip the flat form, and it maps every kind the protocol defines.
			["documentSymbol"] = new JsonObject
			{
				["hierarchicalDocumentSymbolSupport"] = true,
				["symbolKind"] = new JsonObject { ["valueSet"] = SupportedSymbolKinds() },
			},

			["codeAction"] = new JsonObject
			{
				["dynamicRegistration"] = false,

				// The provider consumes the literal CodeAction shape, so the server may skip the bare command form.
				["codeActionLiteralSupport"] = new JsonObject
				{
					["codeActionKind"] = new JsonObject { ["valueSet"] = ToJsonArray(options.CodeActionKinds) },
				},

				["isPreferredSupport"] = true,
				// A server that computes an action's edit on demand offers the action with `data` alone, and the provider sends `codeAction/resolve`
				// for the one action the user chooses; the properties name what the resolved action adds.
				["dataSupport"] = true,
				["resolveSupport"] = new JsonObject { ["properties"] = new JsonArray("edit", "command") },
			},

			["references"] = new JsonObject { ["dynamicRegistration"] = false },
			["documentHighlight"] = new JsonObject { ["dynamicRegistration"] = false },
			["selectionRange"] = new JsonObject { ["dynamicRegistration"] = false },
			["codeLens"] = new JsonObject { ["dynamicRegistration"] = false },
			["colorProvider"] = new JsonObject { ["dynamicRegistration"] = false },
			["linkedEditingRange"] = new JsonObject { ["dynamicRegistration"] = false },
			["inlineValue"] = new JsonObject { ["dynamicRegistration"] = false },
			["callHierarchy"] = new JsonObject { ["dynamicRegistration"] = false },
			["typeHierarchy"] = new JsonObject { ["dynamicRegistration"] = false },
			["documentLink"] = new JsonObject { ["dynamicRegistration"] = false, ["tooltipSupport"] = true },
			["inlineCompletion"] = new JsonObject { ["dynamicRegistration"] = false },

			// A server that computes the tooltip of a hint on demand lists the hint with `data` alone, and the provider sends `inlayHint/resolve`
			// for the hint the user points at; the properties name what the resolved hint adds.
			["inlayHint"] = new JsonObject
			{
				["dynamicRegistration"] = false,

				["resolveSupport"] = new JsonObject
				{
					["properties"] = new JsonArray("tooltip", "textEdits", "label.tooltip", "label.location", "label.command"),
				},
			},

			// The provider reads the default-behavior answer of prepareRename, which a server sends only to a client that asks for it by the
			// value 1 of the prepareSupportDefaultBehavior enumeration (Identifier).
			["rename"] = new JsonObject
			{
				["dynamicRegistration"] = false,
				["prepareSupport"] = true,
				["prepareSupportDefaultBehavior"] = 1,
			},

			["formatting"] = new JsonObject { ["dynamicRegistration"] = false },
			["rangeFormatting"] = new JsonObject { ["dynamicRegistration"] = false },
			["onTypeFormatting"] = new JsonObject { ["dynamicRegistration"] = false },

			// The folding margin folds whole lines, so the server leaves out the character members, and the provider reads the kinds the model
			// names and the collapsed text that stands in for the hidden lines.
			["foldingRange"] = new JsonObject
			{
				["dynamicRegistration"] = false,
				["lineFoldingOnly"] = true,
				["foldingRangeKind"] = new JsonObject { ["valueSet"] = new JsonArray("comment", "imports", "region") },
				["foldingRange"] = new JsonObject { ["collapsedText"] = true },
			},

			// Versioned diagnostics are the precondition for the cached-diagnostics version fences.
			["publishDiagnostics"] = DiagnosticDetailCapabilities(new JsonObject { ["versionSupport"] = true }),
		};

		if (providerOptions.ApplyResourceOperations)
		{
			// The applier stops at the first step that fails and keeps the steps before it, which is the protocol's abort handling. It cannot
			// undo a step, so the transactional modes stay unsaid.
			workspace["workspaceEdit"] = new JsonObject
			{
				["documentChanges"] = true,

				["resourceOperations"] = new JsonArray(
					WorkspaceDocumentChangePayload.CreateKind,
					WorkspaceDocumentChangePayload.RenameKind,
					WorkspaceDocumentChangePayload.DeleteKind
				),

				["failureHandling"] = "abort",
			};
		}

		if (providerOptions.ConfirmAnnotatedEdits)
		{
			// An annotation rides on an entry of documentChanges, so the form is declared with it. The host shows the changes of equal labels as
			// one group, and it asks before it applies an annotated change that needs confirmation.
			JsonObject workspaceEdit = workspace["workspaceEdit"] as JsonObject ?? new JsonObject { ["documentChanges"] = true };

			workspaceEdit["changeAnnotationSupport"] = new JsonObject { ["groupsOnLabel"] = true };
			workspace["workspaceEdit"] = workspaceEdit;
		}

		if (options.SupportsPullDiagnostics)
		{
			// Advertising the pull capability is what makes the server prefer textDocument/diagnostic over the
			// push model; workspace/diagnostic/refresh lets it re-query after a project change, and related
			// reports are consumed by the provider.
			workspace["diagnostics"] = new JsonObject { ["refreshSupport"] = true };

			textDocument["diagnostic"] = DiagnosticDetailCapabilities(
				new JsonObject { ["dynamicRegistration"] = false, ["relatedDocumentSupport"] = true }
			);
		}

		// Label-offset support is the precondition for the offset-pair parameter labels.
		textDocument["signatureHelp"] = new JsonObject
		{
			["signatureInformation"] = new JsonObject
			{
				["documentationFormat"] = new JsonArray("markdown", "plaintext"),
				["parameterInformation"] = new JsonObject { ["labelOffsetSupport"] = true },
				// The request context can carry an explicit null activeParameter, which 3.18 allows only when this is declared.
				["noActiveParameterSupport"] = true,
			},

			["contextSupport"] = true,
		};

		JsonArray tokenModifiers = ToJsonArray(s_supportedSemanticTokenModifiers);

		if (options.ExtraSemanticTokenModifiers is { Count: > 0 } extraModifiers)
		{
			foreach (string modifier in extraModifiers)
				tokenModifiers.Add(modifier);
		}

		textDocument["semanticTokens"] = new JsonObject
		{
			// The provider asks for the tokens of a visible range first, and for the whole document as a delta of the set it holds.
			["requests"] = new JsonObject
			{
				["range"] = true,
				["full"] = new JsonObject { ["delta"] = true },
			},

			["tokenTypes"] = ToJsonArray(s_supportedSemanticTokenTypes),
			["tokenModifiers"] = tokenModifiers,
			["formats"] = new JsonArray("relative"),
			["multilineTokenSupport"] = false,
			["overlappingTokenSupport"] = false,
			["augmentsSyntaxTokens"] = true,
		};

		return new JsonObject { ["workspace"] = workspace, ["textDocument"] = textDocument };
	}

	// The diagnostic parser maps the tags, the related locations and the code link, and the editor bindings fade an unnecessary range and strike a
	// deprecated one, so a server sends each of them for the push and the pull model alike.
	private static JsonObject DiagnosticDetailCapabilities(JsonObject capability)
	{
		capability["relatedInformation"] = true;
		capability["tagSupport"] = new JsonObject { ["valueSet"] = new JsonArray((int)DiagnosticTag.Unnecessary, (int)DiagnosticTag.Deprecated) };
		capability["codeDescriptionSupport"] = true;

		return capability;
	}

	private static JsonArray SupportedSymbolKinds()
	{
		JsonArray kinds = [];

		foreach (SymbolKind kind in Enum.GetValues<SymbolKind>())
			kinds.Add((int)kind);

		return kinds;
	}

	private static JsonArray ToJsonArray(IEnumerable<string> values)
	{
		JsonArray array = [];

		foreach (string value in values)
			array.Add(value);

		return array;
	}
}
