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

	private static readonly CodeActionParams s_codeActionParams = new(s_document, s_range, new CodeActionContextPayload([]));

	public static IEnumerable<(string Name, string Method, object Parameters, Func<ILanguageServerClient, CancellationToken, Task> Send)> Cases { get; } =
		[
			("completion", LspMethodNames.Completion, new CompletionParams(s_document, s_position), (c, t) => c.RequestCompletionAsync(new CompletionParams(s_document, s_position), t)),

			(
				"completion resolve",
				LspMethodNames.CompletionResolve,
				new CompletionItemPayload { Label = "x" },
				(c, t) => c.ResolveCompletionItemAsync(new CompletionItemPayload { Label = "x" }, t)
			),

			(
				"code action",
				LspMethodNames.CodeAction,
				s_codeActionParams,
				(c, t) => c.RequestCodeActionsAsync(s_codeActionParams, t)
			),

			(
				"code action resolve",
				LspMethodNames.CodeActionResolve,
				new CodeActionPayload { Title = "fix" },
				(c, t) => c.ResolveCodeActionAsync(new CodeActionPayload { Title = "fix" }, t)
			),

			(
				"execute command",
				LspMethodNames.ExecuteCommand,
				new ExecuteCommandParams("lua.run"),
				(c, t) => c.ExecuteCommandAsync(new ExecuteCommandParams("lua.run"), t)
			),

			(
				"document symbol",
				LspMethodNames.DocumentSymbol,
				new DocumentSymbolParams(s_document),
				(c, t) => c.RequestDocumentSymbolsAsync(new DocumentSymbolParams(s_document), t)
			),

			(
				"workspace symbol",
				LspMethodNames.WorkspaceSymbol,
				new WorkspaceSymbolParams("main"),
				(c, t) => c.RequestWorkspaceSymbolsAsync(new WorkspaceSymbolParams("main"), t)
			),

			(
				"workspace symbol resolve",
				LspMethodNames.WorkspaceSymbolResolve,
				new WorkspaceSymbolPayload { Name = "main" },
				(c, t) => c.ResolveWorkspaceSymbolAsync(new WorkspaceSymbolPayload { Name = "main" }, t)
			),

			(
				"formatting",
				LspMethodNames.Formatting,
				new DocumentFormattingParams(s_document, new FormattingOptionsPayload(4, true)),
				(c, t) => c.RequestFormattingAsync(new DocumentFormattingParams(s_document, new FormattingOptionsPayload(4, true)), t)
			),

			(
				"range formatting",
				LspMethodNames.RangeFormatting,
				new DocumentRangeFormattingParams(s_document, s_range, new FormattingOptionsPayload(4, true)),
				(c, t) => c.RequestRangeFormattingAsync(new DocumentRangeFormattingParams(s_document, s_range, new FormattingOptionsPayload(4, true)), t)
			),

			(
				"on-type formatting",
				LspMethodNames.OnTypeFormatting,
				new DocumentOnTypeFormattingParams(TextDocument: s_document, Position: s_position, Character: "}", Options: new FormattingOptionsPayload(4, true)),

				(c, t) =>
					c.RequestOnTypeFormattingAsync(new DocumentOnTypeFormattingParams(TextDocument: s_document, Position: s_position, Character: "}", Options: new FormattingOptionsPayload(4, true)), t)
			),

			(
				"hover",
				LspMethodNames.Hover,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestHoverAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				"definition",
				LspMethodNames.Definition,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestDefinitionAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				"document links",
				LspMethodNames.DocumentLink,
				s_documentLinkParams,
				(c, t) => c.RequestDocumentLinksAsync(s_documentLinkParams, t)
			),

			(
				"document link resolve",
				LspMethodNames.DocumentLinkResolve,
				new DocumentLinkPayload { Target = "file:///b.ext" },
				(c, t) => c.ResolveDocumentLinkAsync(new DocumentLinkPayload { Target = "file:///b.ext" }, t)
			),

			(
				"inlay hints",
				LspMethodNames.InlayHint,
				s_inlayHintParams,
				(c, t) => c.RequestInlayHintsAsync(s_inlayHintParams, t)
			),

			(
				"inlay hint resolve",
				LspMethodNames.InlayHintResolve,
				new InlayHintPayload { Position = s_position },
				(c, t) => c.ResolveInlayHintAsync(new InlayHintPayload { Position = s_position }, t)
			),

			(
				"code lenses",
				LspMethodNames.CodeLens,
				s_codeLensParams,
				(c, t) => c.RequestCodeLensesAsync(s_codeLensParams, t)
			),

			(
				"code lens resolve",
				LspMethodNames.CodeLensResolve,
				new CodeLensPayload { Range = s_range },
				(c, t) => c.ResolveCodeLensAsync(new CodeLensPayload { Range = s_range }, t)
			),

			(
				"document colors",
				LspMethodNames.DocumentColor,
				s_documentColorParams,
				(c, t) => c.RequestDocumentColorsAsync(s_documentColorParams, t)
			),

			(
				"color presentations",
				LspMethodNames.ColorPresentation,
				s_colorPresentationParams,
				(c, t) => c.RequestColorPresentationsAsync(s_colorPresentationParams, t)
			),

			(
				"linked editing ranges",
				LspMethodNames.LinkedEditingRange,
				s_positionParams,
				(c, t) => c.RequestLinkedEditingRangesAsync(s_positionParams, t)
			),

			(
				"inline values",
				LspMethodNames.InlineValue,
				s_inlineValueParams,
				(c, t) => c.RequestInlineValuesAsync(s_inlineValueParams, t)
			),

			(
				"prepare call hierarchy",
				LspMethodNames.PrepareCallHierarchy,
				s_positionParams,
				(c, t) => c.RequestPrepareCallHierarchyAsync(s_positionParams, t)
			),

			(
				"incoming calls",
				LspMethodNames.IncomingCalls,
				s_hierarchyItemParams,
				(c, t) => c.RequestIncomingCallsAsync(s_hierarchyItemParams, t)
			),

			(
				"outgoing calls",
				LspMethodNames.OutgoingCalls,
				s_hierarchyItemParams,
				(c, t) => c.RequestOutgoingCallsAsync(s_hierarchyItemParams, t)
			),

			(
				"prepare type hierarchy",
				LspMethodNames.PrepareTypeHierarchy,
				s_positionParams,
				(c, t) => c.RequestPrepareTypeHierarchyAsync(s_positionParams, t)
			),

			(
				"supertypes",
				LspMethodNames.Supertypes,
				s_hierarchyItemParams,
				(c, t) => c.RequestSupertypesAsync(s_hierarchyItemParams, t)
			),

			(
				"subtypes",
				LspMethodNames.Subtypes,
				s_hierarchyItemParams,
				(c, t) => c.RequestSubtypesAsync(s_hierarchyItemParams, t)
			),

			(
				"inline completion",
				LspMethodNames.InlineCompletion,
				s_inlineCompletionParams,
				(c, t) => c.RequestInlineCompletionAsync(s_inlineCompletionParams, t)
			),

			(
				"selection range",
				LspMethodNames.SelectionRange,
				s_selectionRangeParams,
				(c, t) => c.RequestSelectionRangesAsync(s_selectionRangeParams, t)
			),

			(
				"document highlight",
				LspMethodNames.DocumentHighlight,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestDocumentHighlightsAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				"type definition",
				LspMethodNames.TypeDefinition,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestTypeDefinitionAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				"declaration",
				LspMethodNames.Declaration,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestDeclarationAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				"implementation",
				LspMethodNames.Implementation,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestImplementationAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				"references",
				LspMethodNames.References,
				new ReferenceParams(s_document, s_position, new ReferenceContextPayload(IncludeDeclaration: true)),
				(c, t) => c.RequestReferencesAsync(new ReferenceParams(s_document, s_position, new ReferenceContextPayload(IncludeDeclaration: true)), t)
			),

			(
				"prepare rename",
				LspMethodNames.PrepareRename,
				new TextDocumentPositionParams(s_document, s_position),
				(c, t) => c.RequestPrepareRenameAsync(new TextDocumentPositionParams(s_document, s_position), t)
			),

			(
				"rename",
				LspMethodNames.Rename,
				new RenameParams(s_document, s_position, "renamed"),
				(c, t) => c.RequestRenameAsync(new RenameParams(s_document, s_position, "renamed"), t)
			),

			(
				"signature help",
				LspMethodNames.SignatureHelp,
				new SignatureHelpParams(s_document, s_position),
				(c, t) => c.RequestSignatureHelpAsync(new SignatureHelpParams(s_document, s_position), t)
			),

			(
				"folding range",
				LspMethodNames.FoldingRange,
				new FoldingRangeParams(s_document),
				(c, t) => c.RequestFoldingRangesAsync(new FoldingRangeParams(s_document), t)
			),

			(
				"semantic tokens",
				LspMethodNames.SemanticTokensFull,
				new SemanticTokensParams(s_document),
				(c, t) => c.RequestSemanticTokensAsync(new SemanticTokensParams(s_document), t)
			),

			(
				"document diagnostic",
				LspMethodNames.DocumentDiagnostic,
				new DocumentDiagnosticParams(s_document, "previous"),
				(c, t) => c.RequestDocumentDiagnosticsAsync(new DocumentDiagnosticParams(s_document, "previous"), t)
			),

			(
				"workspace diagnostic",
				LspMethodNames.WorkspaceDiagnostic,
				s_workspaceDiagnosticParams,
				(c, t) => c.RequestWorkspaceDiagnosticsAsync(s_workspaceDiagnosticParams, t)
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
	public void EveryMethod_RejectsANullClient()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LanguageServerClientExtensions.RequestHoverAsync(null!, new TextDocumentPositionParams(s_document, s_position), CancellationToken.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LanguageServerClientExtensions.ResolveCodeActionAsync(null!, new CodeActionPayload(), CancellationToken.None)
		);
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
