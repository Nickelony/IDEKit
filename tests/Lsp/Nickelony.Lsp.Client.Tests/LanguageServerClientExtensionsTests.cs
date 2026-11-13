using System.Reflection;
using System.Text.Json;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class LanguageServerClientExtensionsTests
{
	private static readonly TextDocumentIdentifier s_document = new("file:///a.ext");
	private static readonly PositionPayload s_position = new(1, 2);
	private static readonly RangePayload s_range = new(new PositionPayload(0, 0), new PositionPayload(0, 3));
	private static readonly SelectionRangeParams s_selectionRangeParams = new(s_document, [s_position]);
	private static readonly DocumentLinkParams s_documentLinkParams = new(s_document);
	private static readonly WorkspaceDiagnosticParams s_workspaceDiagnosticParams = new([new PreviousResultIdPayload("file:///a.ext", "r1")]);
	private static readonly InlayHintParams s_inlayHintParams = new(s_document, s_range);
	private static readonly InlineCompletionParams s_inlineCompletionParams = new(s_document, s_position, new InlineCompletionContextPayload(InlineCompletionTriggerKind.Invoked));
	private static readonly InlineValueParams s_inlineValueParams = new(s_document, s_range, new InlineValueContextPayload(FrameId: 7, StoppedLocation: s_range));
	private static readonly CodeLensParams s_codeLensParams = new(s_document);
	private static readonly DocumentColorParams s_documentColorParams = new(s_document);
	private static readonly ColorPresentationParams s_colorPresentationParams = new(s_document, new ColorPayload(Red: 1.0, Green: 0.5, Blue: 0.0, Alpha: 1.0), s_range);
	private static readonly TextDocumentPositionParams s_positionParams = new(s_document, s_position);
	private static readonly HierarchyItemParams s_hierarchyItemParams = new(new HierarchyItemPayload { Name = "f" });

	private static readonly SemanticTokensDeltaParams s_semanticTokensDeltaParams = new(s_document, "result-1");
	private static readonly SemanticTokensRangeParams s_semanticTokensRangeParams = new(s_document, s_range);
	private static readonly WillSaveTextDocumentParams s_willSaveParams = new(s_document, TextDocumentSaveReason.Manual);
	private static readonly CreateFilesParams s_createFilesParams = new([new FileCreatePayload("file:///new.ext")]);
	private static readonly RenameFilesParams s_renameFilesParams = new([new FileRenamePayload("file:///old.ext", "file:///new.ext")]);
	private static readonly DeleteFilesParams s_deleteFilesParams = new([new FileDeletePayload("file:///gone.ext")]);

	private static readonly CodeActionParams s_codeActionParams = new(s_document, s_range, new CodeActionContextPayload([]));

	public static IEnumerable<(string Name, string Method, object Parameters, Func<ILanguageServerClient, CancellationToken, Task> Send)> Cases { get; } =
		[
			(nameof(LanguageServerClientExtensions.RequestCompletionAsync), LspMethodNames.Completion, new CompletionParams(s_document, s_position), (c, t) => c.RequestCompletionAsync(new CompletionParams(s_document, s_position), t)),

			(
				nameof(LanguageServerClientExtensions.ResolveCompletionItemAsync),
				LspMethodNames.CompletionResolve,
				new CompletionItemPayload { Label = "x" },
				(c, t) => c.ResolveCompletionItemAsync(new CompletionItemPayload { Label = "x" }, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestCodeActionAsync),
				LspMethodNames.CodeAction,
				s_codeActionParams,
				(c, t) => c.RequestCodeActionAsync(s_codeActionParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.ResolveCodeActionAsync),
				LspMethodNames.CodeActionResolve,
				new CodeActionPayload { Title = "fix" },
				(c, t) => c.ResolveCodeActionAsync(new CodeActionPayload { Title = "fix" }, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestExecuteCommandAsync),
				LspMethodNames.ExecuteCommand,
				new ExecuteCommandParams("lua.run"),
				(c, t) => c.RequestExecuteCommandAsync(new ExecuteCommandParams("lua.run"), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestDocumentSymbolAsync),
				LspMethodNames.DocumentSymbol,
				new DocumentSymbolParams(s_document),
				(c, t) => c.RequestDocumentSymbolAsync(new DocumentSymbolParams(s_document), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestWorkspaceSymbolAsync),
				LspMethodNames.WorkspaceSymbol,
				new WorkspaceSymbolParams("main"),
				(c, t) => c.RequestWorkspaceSymbolAsync(new WorkspaceSymbolParams("main"), t)
			),

			(
				nameof(LanguageServerClientExtensions.ResolveWorkspaceSymbolAsync),
				LspMethodNames.WorkspaceSymbolResolve,
				new WorkspaceSymbolPayload { Name = "main" },
				(c, t) => c.ResolveWorkspaceSymbolAsync(new WorkspaceSymbolPayload { Name = "main" }, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestFormattingAsync),
				LspMethodNames.Formatting,
				new DocumentFormattingParams(s_document, new FormattingOptionsPayload(4, true)),
				(c, t) => c.RequestFormattingAsync(new DocumentFormattingParams(s_document, new FormattingOptionsPayload(4, true)), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestRangeFormattingAsync),
				LspMethodNames.RangeFormatting,
				new DocumentRangeFormattingParams(s_document, s_range, new FormattingOptionsPayload(4, true)),
				(c, t) => c.RequestRangeFormattingAsync(new DocumentRangeFormattingParams(s_document, s_range, new FormattingOptionsPayload(4, true)), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestOnTypeFormattingAsync),
				LspMethodNames.OnTypeFormatting,
				new DocumentOnTypeFormattingParams(TextDocument: s_document, Position: s_position, Character: "}", Options: new FormattingOptionsPayload(4, true)),

				(c, t) =>
					c.RequestOnTypeFormattingAsync(new DocumentOnTypeFormattingParams(TextDocument: s_document, Position: s_position, Character: "}", Options: new FormattingOptionsPayload(4, true)), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestHoverAsync),
				LspMethodNames.Hover,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestHoverAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestDefinitionAsync),
				LspMethodNames.Definition,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestDefinitionAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestDocumentLinkAsync),
				LspMethodNames.DocumentLink,
				s_documentLinkParams,
				(c, t) => c.RequestDocumentLinkAsync(s_documentLinkParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.ResolveDocumentLinkAsync),
				LspMethodNames.DocumentLinkResolve,
				new DocumentLinkPayload { Target = "file:///b.ext" },
				(c, t) => c.ResolveDocumentLinkAsync(new DocumentLinkPayload { Target = "file:///b.ext" }, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestInlayHintAsync),
				LspMethodNames.InlayHint,
				s_inlayHintParams,
				(c, t) => c.RequestInlayHintAsync(s_inlayHintParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.ResolveInlayHintAsync),
				LspMethodNames.InlayHintResolve,
				new InlayHintPayload { Position = s_position },
				(c, t) => c.ResolveInlayHintAsync(new InlayHintPayload { Position = s_position }, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestCodeLensAsync),
				LspMethodNames.CodeLens,
				s_codeLensParams,
				(c, t) => c.RequestCodeLensAsync(s_codeLensParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.ResolveCodeLensAsync),
				LspMethodNames.CodeLensResolve,
				new CodeLensPayload { Range = s_range },
				(c, t) => c.ResolveCodeLensAsync(new CodeLensPayload { Range = s_range }, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestDocumentColorAsync),
				LspMethodNames.DocumentColor,
				s_documentColorParams,
				(c, t) => c.RequestDocumentColorAsync(s_documentColorParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestColorPresentationAsync),
				LspMethodNames.ColorPresentation,
				s_colorPresentationParams,
				(c, t) => c.RequestColorPresentationAsync(s_colorPresentationParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestLinkedEditingRangeAsync),
				LspMethodNames.LinkedEditingRange,
				s_positionParams,
				(c, t) => c.RequestLinkedEditingRangeAsync(s_positionParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestInlineValueAsync),
				LspMethodNames.InlineValue,
				s_inlineValueParams,
				(c, t) => c.RequestInlineValueAsync(s_inlineValueParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestPrepareCallHierarchyAsync),
				LspMethodNames.PrepareCallHierarchy,
				s_positionParams,
				(c, t) => c.RequestPrepareCallHierarchyAsync(s_positionParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestIncomingCallsAsync),
				LspMethodNames.IncomingCalls,
				s_hierarchyItemParams,
				(c, t) => c.RequestIncomingCallsAsync(s_hierarchyItemParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestOutgoingCallsAsync),
				LspMethodNames.OutgoingCalls,
				s_hierarchyItemParams,
				(c, t) => c.RequestOutgoingCallsAsync(s_hierarchyItemParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestPrepareTypeHierarchyAsync),
				LspMethodNames.PrepareTypeHierarchy,
				s_positionParams,
				(c, t) => c.RequestPrepareTypeHierarchyAsync(s_positionParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestSupertypesAsync),
				LspMethodNames.Supertypes,
				s_hierarchyItemParams,
				(c, t) => c.RequestSupertypesAsync(s_hierarchyItemParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestSubtypesAsync),
				LspMethodNames.Subtypes,
				s_hierarchyItemParams,
				(c, t) => c.RequestSubtypesAsync(s_hierarchyItemParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestInlineCompletionAsync),
				LspMethodNames.InlineCompletion,
				s_inlineCompletionParams,
				(c, t) => c.RequestInlineCompletionAsync(s_inlineCompletionParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestSelectionRangeAsync),
				LspMethodNames.SelectionRange,
				s_selectionRangeParams,
				(c, t) => c.RequestSelectionRangeAsync(s_selectionRangeParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestDocumentHighlightAsync),
				LspMethodNames.DocumentHighlight,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestDocumentHighlightAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestTypeDefinitionAsync),
				LspMethodNames.TypeDefinition,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestTypeDefinitionAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestDeclarationAsync),
				LspMethodNames.Declaration,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestDeclarationAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestImplementationAsync),
				LspMethodNames.Implementation,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestImplementationAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestReferencesAsync),
				LspMethodNames.References,
				new ReferenceParams(s_document, s_position, new ReferenceContextPayload(IncludeDeclaration: true)),
				(c, t) => c.RequestReferencesAsync(new ReferenceParams(s_document, s_position, new ReferenceContextPayload(IncludeDeclaration: true)), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestPrepareRenameAsync),
				LspMethodNames.PrepareRename,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestPrepareRenameAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestRenameAsync),
				LspMethodNames.Rename,
				new RenameParams(s_document, s_position, "renamed"),
				(c, t) => c.RequestRenameAsync(new RenameParams(s_document, s_position, "renamed"), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestSignatureHelpAsync),
				LspMethodNames.SignatureHelp,
				new SignatureHelpParams(s_document, s_position),
				(c, t) => c.RequestSignatureHelpAsync(new SignatureHelpParams(s_document, s_position), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestFoldingRangeAsync),
				LspMethodNames.FoldingRange,
				new FoldingRangeParams(s_document),
				(c, t) => c.RequestFoldingRangeAsync(new FoldingRangeParams(s_document), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestSemanticTokensFullAsync),
				LspMethodNames.SemanticTokensFull,
				new SemanticTokensParams(s_document),
				(c, t) => c.RequestSemanticTokensFullAsync(new SemanticTokensParams(s_document), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestDocumentDiagnosticAsync),
				LspMethodNames.DocumentDiagnostic,
				new DocumentDiagnosticParams(s_document, "previous"),
				(c, t) => c.RequestDocumentDiagnosticAsync(new DocumentDiagnosticParams(s_document, "previous"), t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestWorkspaceDiagnosticAsync),
				LspMethodNames.WorkspaceDiagnostic,
				s_workspaceDiagnosticParams,
				(c, t) => c.RequestWorkspaceDiagnosticAsync(s_workspaceDiagnosticParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestSemanticTokensFullDeltaAsync),
				LspMethodNames.SemanticTokensFullDelta,
				s_semanticTokensDeltaParams,
				(c, t) => c.RequestSemanticTokensFullDeltaAsync(s_semanticTokensDeltaParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestSemanticTokensRangeAsync),
				LspMethodNames.SemanticTokensRange,
				s_semanticTokensRangeParams,
				(c, t) => c.RequestSemanticTokensRangeAsync(s_semanticTokensRangeParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestWillSaveWaitUntilAsync),
				LspMethodNames.WillSaveWaitUntil,
				s_willSaveParams,
				(c, t) => c.RequestWillSaveWaitUntilAsync(s_willSaveParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestWillCreateFilesAsync),
				LspMethodNames.WillCreateFiles,
				s_createFilesParams,
				(c, t) => c.RequestWillCreateFilesAsync(s_createFilesParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestWillRenameFilesAsync),
				LspMethodNames.WillRenameFiles,
				s_renameFilesParams,
				(c, t) => c.RequestWillRenameFilesAsync(s_renameFilesParams, t)
			),

			(
				nameof(LanguageServerClientExtensions.RequestWillDeleteFilesAsync),
				LspMethodNames.WillDeleteFiles,
				s_deleteFilesParams,
				(c, t) => c.RequestWillDeleteFilesAsync(s_deleteFilesParams, t)
			),
		];

	[TestMethod]
	public async Task EveryMethod_SendsItsRequestWithTheParametersAndTheTokenThroughTheClient()
	{
		using var cancellation = new CancellationTokenSource();
		var client = new RecordingRequestClient();

		foreach ((string name, string method, object parameters, Func<ILanguageServerClient, CancellationToken, Task> send) in Cases)
		{
			client.Sent.Clear();

			await send(client, cancellation.Token);

			Assert.HasCount(1, client.Sent, name);
			Assert.AreEqual(method, client.Sent[0].Method, name);
			Assert.AreEqual(parameters, client.Sent[0].Parameters, name);
			Assert.AreEqual(cancellation.Token, client.Sent[0].CancellationToken, name);
		}
	}

	[TestMethod]
	public void EveryPublicMethod_HasExactlyOneCase()
	{
		string[] methods = [.. typeof(LanguageServerClientExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static).Select(method => method.Name).Distinct()];
		string[] cased = [.. Cases.Select(entry => entry.Name)];

		Assert.IsEmpty(methods.Except(cased).Order(StringComparer.Ordinal), "Methods of the facade that no case sends");
		Assert.IsEmpty(cased.Except(methods).Order(StringComparer.Ordinal), "Cases that name no method of the facade");
		Assert.IsEmpty(cased.GroupBy(name => name).Where(group => group.Count() > 1).Select(group => group.Key), "Methods with several cases");
	}

	[TestMethod]
	public void EveryMethod_IsNamedForTheConstantItSendsOrTheItemItResolves()
	{
		Dictionary<string, string> constants = typeof(LspMethodNames)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(field => field.IsLiteral)
			.GroupBy(field => (string)field.GetRawConstantValue()!, field => field.Name)
			.ToDictionary(group => group.Key, group => group.First());

		foreach ((string name, string method, _, _) in Cases)
		{
			string constant = constants[method];

			if (name.StartsWith("Resolve", StringComparison.Ordinal))
			{
				// A resolve request names the item it resolves, which its constant spells before the word Resolve.
				string item = constant.EndsWith("Resolve", StringComparison.Ordinal) ? constant[..^"Resolve".Length] : constant;

				Assert.StartsWith("Resolve" + item, name, $"{name} resolves the item of {method}");
				continue;
			}

			Assert.AreEqual($"Request{constant}Async", name, $"The method that sends {method}");
		}
	}

	[TestMethod]
	public async Task ARequest_ReturnsTheResultTheClientAnswered()
	{
		var hover = new HoverResponse { Contents = [new MarkupContentPayload { Kind = MarkupKind.PlainText, Value = "text" }] };
		var client = new RecordingRequestClient { Answer = hover };

		HoverResponse? result = await client.RequestHoverAsync(new TextDocumentPositionParams(s_document, s_position), CancellationToken.None);

		Assert.AreSame(hover, result);
	}

	[TestMethod]
	public async Task ARequest_PassesAnAnswerOfNullThrough()
	{
		var client = new RecordingRequestClient();
		Assert.IsNull(await client.RequestHoverAsync(new TextDocumentPositionParams(s_document, s_position), CancellationToken.None));
	}

	[TestMethod]
	public async Task ARequest_LetsTheExceptionOfTheClientPropagate()
	{
		var client = new RecordingRequestClient { Failure = new InvalidOperationException("no connection") };

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			client.RequestHoverAsync(new TextDocumentPositionParams(s_document, s_position), CancellationToken.None)
		);
	}

	[TestMethod]
	public async Task EveryMethod_RejectsANullClient()
	{
		foreach ((string name, _, _, Func<ILanguageServerClient, CancellationToken, Task> send) in Cases)
			await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => send(null!, CancellationToken.None), name);
	}

	[TestMethod]
	public void AResolveMethod_RejectsANullPayload()
	{
		var client = new RecordingRequestClient();

		Assert.ThrowsExactly<ArgumentNullException>(() => client.ResolveCompletionItemAsync(null!, CancellationToken.None));
		Assert.ThrowsExactly<ArgumentNullException>(() => client.ResolveCodeActionAsync(null!, CancellationToken.None));
		Assert.ThrowsExactly<ArgumentNullException>(() => client.ResolveWorkspaceSymbolAsync(null!, CancellationToken.None));
	}

	[TestMethod]
	public async Task TheUntypedSend_StillCarriesARequestTheFacadeDoesNotModel()
	{
		var client = new RecordingRequestClient();

		await client.SendRequestAsync<JsonElement?>("custom/request", new { value = 1 }, CancellationToken.None);

		Assert.AreEqual("custom/request", client.Sent[0].Method);
	}

	/// <summary>Records each request and answers it with a configured value or failure.</summary>
	private sealed class RecordingRequestClient : ILanguageServerClient
	{
		public List<(string Method, object Parameters, CancellationToken CancellationToken)> Sent { get; } = [];

		public object? Answer { get; init; }

		public Exception? Failure { get; init; }

		public bool IsReady => true;

		public long ConnectionGeneration => 1;

		public NegotiatedServerCapabilities NegotiatedCapabilities => NegotiatedServerCapabilities.None;

		public WorkspaceFoldersSnapshot WorkspaceFolders => new(Version: 0, [], []);

		public event EventHandler<WorkspaceFoldersChangedEventArgs>? WorkspaceFoldersChanged
		{
			add { }
			remove { }
		}

		public Task<bool> AddWorkspaceFolderAsync(string directoryPath, CancellationToken cancellationToken) => throw new NotSupportedException();

		public IDisposable SubscribePartialResults<TResult>(string token, Action<TResult> handler) => throw new NotSupportedException();

		public Task<bool> RemoveWorkspaceFolderAsync(string directoryPath, CancellationToken cancellationToken) => throw new NotSupportedException();

		public event EventHandler<DiagnosticsPublishedEventArgs>? DiagnosticsPublished
		{
			add { }
			remove { }
		}

		public event EventHandler? SemanticTokensRefreshRequested
		{
			add { }
			remove { }
		}

		public event EventHandler? DiagnosticRefreshRequested
		{
			add { }
			remove { }
		}

		public event EventHandler<ServerRefreshRequestedEventArgs>? ServerRefreshRequested
		{
			add { }
			remove { }
		}

		public event EventHandler? NegotiatedCapabilitiesChanged
		{
			add { }
			remove { }
		}

		public event EventHandler<ConnectionUnavailableEventArgs>? ConnectionUnavailable
		{
			add { }
			remove { }
		}

		public Task<TResult> SendRequestAsync<TResult>(string method, object parameters, CancellationToken cancellationToken)
		{
			Sent.Add((method, parameters, cancellationToken));
			return Failure is null ? Task.FromResult((TResult)Answer!) : Task.FromException<TResult>(Failure);
		}

		public Task<LanguageServerStartupResult> EnsureStartedAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

		public Task StopAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

		public bool TryMarkConnectionUnhealthy(long connectionGeneration) => throw new NotSupportedException();

		public bool TryMarkConnectionUnresponsive(long connectionGeneration) => throw new NotSupportedException();

		public Task SetTraceAsync(TraceValue value, CancellationToken cancellationToken) => throw new NotSupportedException();

		public Task SendNotificationAsync(string method, object? parameters, CancellationToken cancellationToken) =>
			throw new NotSupportedException();

		public Task PushSettingsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

		public void Dispose() { }

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
