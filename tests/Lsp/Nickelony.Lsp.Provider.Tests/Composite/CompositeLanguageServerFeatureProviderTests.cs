using System.Reflection;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how the composite routes a request to its members and merges their answers, over members that answer
/// from a table.
/// </summary>
[TestClass]
public sealed class CompositeLanguageServerFeatureProviderTests
{
	private static readonly DocumentUri s_document = TestDocumentUris.Of(TestPaths.Script("a.test"));
	private static readonly DocumentUri s_otherDocument = TestDocumentUris.Of(TestPaths.Script("b.other"));

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task GetCompletionItemsAsync_JoinsTheItemsOfTheMembersInMemberOrder()
	{
		StubFeatureProvider first = Member().Answer<IReadOnlyList<CompletionItem>>("GetCompletionItemsAsync", [new CompletionItem("alpha")]);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<CompletionItem>>("GetCompletionItemsAsync", [new CompletionItem("beta"), new CompletionItem("gamma")]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		IReadOnlyList<CompletionItem> items = await composite.GetCompletionItemsAsync(
			new CompletionRequest(s_document, "x", 1),
			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["alpha", "beta", "gamma"], items.Select(item => item.Label));
	}

	[TestMethod]
	public async Task GetCompletionItemsAsync_AMemberThatThrows_CountsAsEmptyAndHidesNothingOfTheOther()
	{
		StubFeatureProvider broken = Member().Fail("GetCompletionItemsAsync", new InvalidOperationException("The member failed."));
		StubFeatureProvider healthy = Member().Answer<IReadOnlyList<CompletionItem>>("GetCompletionItemsAsync", [new CompletionItem("alpha")]);

		using var logger = new RecordingLogger();
		using var composite = new CompositeLanguageServerFeatureProvider([broken, healthy], logger: logger);

		IReadOnlyList<CompletionItem> items = await composite.GetCompletionItemsAsync(
			new CompletionRequest(s_document, "x", 1),
			TestContext.CancellationToken
		);

		Assert.AreEqual("alpha", Assert.ContainsSingle(items).Label);
		Assert.IsTrue(logger.HasEntryAtLeast(Microsoft.Extensions.Logging.LogLevel.Warning));
	}

	[TestMethod]
	public async Task GetCompletionItemsAsync_ACanceledCaller_Throws()
	{
		StubFeatureProvider member = Member()
			.Handle("GetCompletionItemsAsync", arguments => Task.FromCanceled<IReadOnlyList<CompletionItem>>((CancellationToken)arguments[1]!));

		using var composite = new CompositeLanguageServerFeatureProvider([member]);
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			composite.GetCompletionItemsAsync(new CompletionRequest(s_document, "x", 1), cancellation.Token)
		);
	}

	[TestMethod]
	public async Task GetCompletionItemsAsync_ATypedCharacter_GoesOnlyToTheMembersThatListIt()
	{
		StubFeatureProvider code = Member(
			isAvailable: true,
			new LanguageServerFeatureProviderCapabilities { SupportsCompletion = true, CompletionTriggerCharacters = ["."] }
		);

		StubFeatureProvider markup = Member(
			isAvailable: true,
			new LanguageServerFeatureProviderCapabilities { SupportsCompletion = true, CompletionTriggerCharacters = ["<"] }
		);

		StubFeatureProvider starting = Member(isAvailable: false);

		using var composite = new CompositeLanguageServerFeatureProvider([code, markup, starting]);

		await composite.GetCompletionItemsAsync(
			new CompletionRequest(documentUri: s_document, documentText: "<", caretOffset: 1, context: CompletionContext.ForCharacter('<')),
			TestContext.CancellationToken
		);

		Assert.DoesNotContain("GetCompletionItemsAsync", code.Calls);
		Assert.Contains("GetCompletionItemsAsync", markup.Calls);
		Assert.Contains("GetCompletionItemsAsync", starting.Calls);

		await composite.GetCompletionItemsAsync(new CompletionRequest(s_document, "x", 1), TestContext.CancellationToken);

		// A request that no typed character caused goes to every member that lists completion.
		Assert.HasCount(1, code.Calls);
		Assert.HasCount(2, markup.Calls);
	}

	[TestMethod]
	public async Task GetCompletionItemsAsync_ATypedCharacterThatOnlyStartsAnEntry_GoesToNoMember()
	{
		StubFeatureProvider arrow = Member(
			isAvailable: true,
			new LanguageServerFeatureProviderCapabilities { SupportsCompletion = true, CompletionTriggerCharacters = ["->"] }
		);

		using var composite = new CompositeLanguageServerFeatureProvider([arrow]);

		await composite.GetCompletionItemsAsync(
			new CompletionRequest(documentUri: s_document, documentText: "a-", caretOffset: 2, context: CompletionContext.ForCharacter('-')),
			TestContext.CancellationToken
		);

		Assert.DoesNotContain("GetCompletionItemsAsync", arrow.Calls);
		Assert.IsEmpty(((ICompletionTriggerCharacters)composite).TriggerCharacters);
	}

	[TestMethod]
	public async Task GetSignatureHelpAsync_ATypedCharacter_GoesToTheMembersThatListItAsATriggerOrARetrigger()
	{
		StubFeatureProvider trigger = Member(
			isAvailable: true,
			new LanguageServerFeatureProviderCapabilities { SupportsSignatureHelp = true, SignatureHelpTriggerCharacters = ["("] }
		);

		StubFeatureProvider retrigger = Member(
			isAvailable: true,
			new LanguageServerFeatureProviderCapabilities { SupportsSignatureHelp = true, SignatureHelpRetriggerCharacters = [","] }
		);

		StubFeatureProvider other = Member(
			isAvailable: true,
			new LanguageServerFeatureProviderCapabilities { SupportsSignatureHelp = true, SignatureHelpTriggerCharacters = ["["] }
		);

		using var composite = new CompositeLanguageServerFeatureProvider([trigger, retrigger, other]);

		var context = new SignatureHelpContext(SignatureHelpTriggerKind.TriggerCharacter, triggerCharacter: ',');

		await composite.GetSignatureHelpAsync(
			new SignatureHelpRequest(documentUri: s_document, documentText: "f(a,", caretOffset: 4, context),
			TestContext.CancellationToken
		);

		Assert.DoesNotContain("GetSignatureHelpAsync", trigger.Calls);
		Assert.Contains("GetSignatureHelpAsync", retrigger.Calls);
		Assert.DoesNotContain("GetSignatureHelpAsync", other.Calls);
	}

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_GoesOnlyToTheMembersThatListTheTypedCharacter()
	{
		IReadOnlyList<TextEdit> edit = [new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)), "x")];

		StubFeatureProvider braces = Member(
			isAvailable: true,
			new LanguageServerFeatureProviderCapabilities { SupportsOnTypeFormatting = true, OnTypeFormattingTriggerCharacters = ["}"] }
		);

		StubFeatureProvider semicolons = Member(
				isAvailable: true,
				new LanguageServerFeatureProviderCapabilities { SupportsOnTypeFormatting = true, OnTypeFormattingTriggerCharacters = [";"] }
			)
			.Answer<IReadOnlyList<TextEdit>?>("GetOnTypeFormattingEditsAsync", edit);

		using var composite = new CompositeLanguageServerFeatureProvider([braces, semicolons]);

		IReadOnlyList<TextEdit>? answer = await composite.GetOnTypeFormattingEditsAsync(
			new OnTypeFormattingRequest(
				documentUri: s_document,
				documentText: "a;",
				caretOffset: 2,
				triggerCharacter: ';',
				options: new FormattingOptions()
			),

			TestContext.CancellationToken
		);

		Assert.AreSame(edit, answer);
		Assert.DoesNotContain("GetOnTypeFormattingEditsAsync", braces.Calls);
	}

	[TestMethod]
	public async Task GetFormattingEditsAsync_TakesTheEditsOfTheFirstMemberThatHasSome()
	{
		IReadOnlyList<TextEdit> edits = [new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)), "x")];

		StubFeatureProvider noChange = FormattingMember().Answer<IReadOnlyList<TextEdit>?>("GetFormattingEditsAsync", []);
		StubFeatureProvider formatting = FormattingMember().Answer<IReadOnlyList<TextEdit>?>("GetFormattingEditsAsync", edits);
		StubFeatureProvider later = FormattingMember().Answer<IReadOnlyList<TextEdit>?>("GetFormattingEditsAsync", [edits[0], edits[0]]);

		using var composite = new CompositeLanguageServerFeatureProvider([noChange, formatting, later]);

		IReadOnlyList<TextEdit>? answer = await composite.GetFormattingEditsAsync(FormattingRequestOf(), TestContext.CancellationToken);

		Assert.AreSame(edits, answer);
		Assert.IsEmpty(later.Calls);
	}

	[TestMethod]
	public async Task GetFormattingEditsAsync_NoMemberHasEdits_AnswersTheEmptyListOfAMemberThatNeedsNoChange_ElseNull()
	{
		StubFeatureProvider noChange = FormattingMember().Answer<IReadOnlyList<TextEdit>?>("GetFormattingEditsAsync", []);
		StubFeatureProvider declining = FormattingMember();

		using var withNoChange = new CompositeLanguageServerFeatureProvider([declining, noChange]);
		using var withoutAnswer = new CompositeLanguageServerFeatureProvider([FormattingMember(), FormattingMember()]);

		IReadOnlyList<TextEdit>? empty = await withNoChange.GetFormattingEditsAsync(FormattingRequestOf(), TestContext.CancellationToken);

		Assert.IsNotNull(empty);
		Assert.IsEmpty(empty);

		Assert.IsNull(await withoutAnswer.GetFormattingEditsAsync(FormattingRequestOf(), TestContext.CancellationToken));
	}

	[TestMethod]
	public void TriggerCharacters_AreTheJoinedListsOfTheMembers()
	{
		StubFeatureProvider first = Member(
			isAvailable: true,

			new LanguageServerFeatureProviderCapabilities
			{
				CompletionTriggerCharacters = [".", ":"],
				SignatureHelpTriggerCharacters = ["("],
				SignatureHelpRetriggerCharacters = [","],
				OnTypeFormattingTriggerCharacters = ["}"],
			}
		);

		StubFeatureProvider second = Member(
			isAvailable: true,
			new LanguageServerFeatureProviderCapabilities { CompletionTriggerCharacters = [":", "<"], SignatureHelpTriggerCharacters = ["("] }
		);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		Assert.AreSequenceEqual(['.', ':', '<'], ((ICompletionTriggerCharacters)composite).TriggerCharacters);
		Assert.AreSequenceEqual(['('], ((ISignatureHelpTriggerCharacters)composite).TriggerCharacters);
		Assert.AreSequenceEqual([','], ((ISignatureHelpTriggerCharacters)composite).RetriggerCharacters);
		Assert.AreSequenceEqual(['}'], ((IOnTypeFormattingTriggerCharacters)composite).TriggerCharacters);
	}

	[TestMethod]
	public async Task GetHoverAsync_JoinsTheContentsAndKeepsTheRangeOfTheFirst()
	{
		StubFeatureProvider first = Member()
			.Answer<HoverInformation?>(
				"GetHoverAsync",
				new HoverInformation(new MarkupContent("`int`", MarkupKind.Markdown)) { Range = new TextRange(0, 3) }
			);

		StubFeatureProvider second = Member()
			.Answer<HoverInformation?>("GetHoverAsync", new HoverInformation(new MarkupContent("A counter.", MarkupKind.PlainText)));

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		HoverInformation? hover = await composite.GetHoverAsync(new HoverRequest(s_document, "int x", 1), TestContext.CancellationToken);

		Assert.IsNotNull(hover);
		Assert.AreEqual("`int`\n\n---\n\nA counter.", hover.Content.Value);
		Assert.AreEqual(MarkupKind.Markdown, hover.Content.Kind);
		Assert.AreEqual(new TextRange(0, 3), hover.Range);
	}

	[TestMethod]
	public async Task GetHoverAsync_PlainContentsOnly_StayPlainText()
	{
		StubFeatureProvider first = Member().Answer<HoverInformation?>("GetHoverAsync", new HoverInformation(new MarkupContent("one")));
		StubFeatureProvider second = Member().Answer<HoverInformation?>("GetHoverAsync", new HoverInformation(new MarkupContent("two")));

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		HoverInformation? hover = await composite.GetHoverAsync(new HoverRequest(s_document, "x", 0), TestContext.CancellationToken);

		Assert.AreEqual("one\n\ntwo", hover?.Content.Value);
		Assert.AreEqual(MarkupKind.PlainText, hover?.Content.Kind);
	}

	[TestMethod]
	public async Task GetHoverAsync_OnlyOneMemberAnswers_ReturnsItsAnswerUnchanged()
	{
		var content = new HoverInformation(new MarkupContent("only"));

		StubFeatureProvider silent = Member();
		StubFeatureProvider answering = Member().Answer<HoverInformation?>("GetHoverAsync", content);

		using var composite = new CompositeLanguageServerFeatureProvider([silent, answering]);

		Assert.AreSame(content, await composite.GetHoverAsync(new HoverRequest(s_document, "x", 0), TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task GetDefinitionAsync_TakesTheFirstMemberThatAnswersAndAsksNoOtherAfterIt()
	{
		var location = new DefinitionLocation(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 3)));

		StubFeatureProvider silent = Member();
		StubFeatureProvider answering = Member().Answer<DefinitionLocation?>("GetDefinitionAsync", location);

		StubFeatureProvider later = Member()
			.Answer<DefinitionLocation?>(
				"GetDefinitionAsync",
				new DefinitionLocation(new TextPositionRange(new TextPosition(9, 0), new TextPosition(9, 3)))
			);

		using var composite = new CompositeLanguageServerFeatureProvider([silent, answering, later]);

		DefinitionLocation? answer = await composite.GetDefinitionAsync(new DefinitionRequest(s_document, "x", "x"), TestContext.CancellationToken);

		Assert.AreSame(location, answer);
		Assert.Contains("GetDefinitionAsync", silent.Calls);
		Assert.DoesNotContain("GetDefinitionAsync", later.Calls);
	}

	[TestMethod]
	public async Task GetReferencesAsync_JoinsTheLocationsAndListsOneThatTwoMembersAnswerOnce()
	{
		var shared = new ReferenceLocation(s_document, new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)));
		var own = new ReferenceLocation(s_document, new TextPositionRange(new TextPosition(4, 0), new TextPosition(4, 1)));
		var sameAsShared = new ReferenceLocation(s_document, new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)));

		StubFeatureProvider first = Member().Answer<IReadOnlyList<ReferenceLocation>>("GetReferencesAsync", [shared]);
		StubFeatureProvider second = Member().Answer<IReadOnlyList<ReferenceLocation>>("GetReferencesAsync", [sameAsShared, own]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		IReadOnlyList<ReferenceLocation> references = await composite.GetReferencesAsync(
			new ReferenceRequest(s_document, "x", 0),
			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual([shared, own], references);
	}

	[TestMethod]
	public async Task GetDocumentSymbolsAsync_NoMemberAnswers_ReturnsNull_AndTheAnswersJoinInMemberOrder()
	{
		var request = new DocumentSymbolRequest(s_document, "x");

		StubFeatureProvider first = Member();
		StubFeatureProvider second = Member();
		StubFeatureProvider third = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([first, second, third]);

		Assert.IsNull(await composite.GetDocumentSymbolsAsync(request, TestContext.CancellationToken));

		var alpha = new DocumentSymbol("alpha", DocumentSymbolKind.Function, new TextRange(0, 1));
		var beta = new DocumentSymbol("beta", DocumentSymbolKind.Function, new TextRange(2, 1));

		first.Answer<IReadOnlyList<DocumentSymbol>?>("GetDocumentSymbolsAsync", [alpha]);
		third.Answer<IReadOnlyList<DocumentSymbol>?>("GetDocumentSymbolsAsync", [beta]);

		Assert.AreSequenceEqual([alpha, beta], await composite.GetDocumentSymbolsAsync(request, TestContext.CancellationToken));

		// A member that answers an empty list has answered: the document has no symbols, which is no reason to keep the ones on show.
		first.Answer<IReadOnlyList<DocumentSymbol>?>("GetDocumentSymbolsAsync", []);
		third.Answer<IReadOnlyList<DocumentSymbol>?>("GetDocumentSymbolsAsync", (IReadOnlyList<DocumentSymbol>?)null);

		IReadOnlyList<DocumentSymbol>? empty = await composite.GetDocumentSymbolsAsync(request, TestContext.CancellationToken);

		Assert.IsNotNull(empty);
		Assert.IsEmpty(empty);
	}

	[TestMethod]
	public async Task GetFoldingRangesAsync_NoMemberAnswers_ReturnsNull_AndAnAnswerJoinsTheLists()
	{
		StubFeatureProvider first = Member();
		StubFeatureProvider second = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		Assert.IsNull(await composite.GetFoldingRangesAsync(new FoldingRangeRequest(s_document, "x"), TestContext.CancellationToken));

		first.Answer<IReadOnlyList<FoldingRange>?>("GetFoldingRangesAsync", [new FoldingRange(1, 3)]);

		IReadOnlyList<FoldingRange>? ranges = await composite.GetFoldingRangesAsync(
			new FoldingRangeRequest(s_document, "x"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(new FoldingRange(1, 3), Assert.ContainsSingle(ranges!));
	}

	[TestMethod]
	public void DiagnosticsChanged_CarriesTheDiagnosticsOfEveryMemberNotOnlyOfTheOneThatRaisedIt()
	{
		Diagnostic held = Warning("held by the first");
		Diagnostic raised = Warning("raised by the second");

		StubFeatureProvider first = Member().Return("GetDiagnostics", new DiagnosticsSnapshot([held], version: null));
		StubFeatureProvider second = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		var received = new List<DiagnosticsChangedEventArgs>();
		object? sender = null;

		composite.DiagnosticsChanged += (eventSender, eventArgs) =>
		{
			sender = eventSender;
			received.Add(eventArgs);
		};

		second.RaiseDiagnosticsChanged(second, new DiagnosticsChangedEventArgs(s_document, [raised], version: null));

		DiagnosticsChangedEventArgs update = Assert.ContainsSingle(received);

		Assert.AreSame(composite, sender);
		Assert.AreSequenceEqual([held, raised], update.Diagnostics);
	}

	[TestMethod]
	public void DiagnosticsChanged_NamesTheOldestVersionTheMembersState()
	{
		Diagnostic held = Warning("held by the first");
		Diagnostic raised = Warning("raised by the second");

		StubFeatureProvider first = Member().Return("GetDiagnostics", new DiagnosticsSnapshot([held], version: 5));
		StubFeatureProvider second = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		DiagnosticsChangedEventArgs? update = null;
		composite.DiagnosticsChanged += (_, eventArgs) => update = eventArgs;

		second.RaiseDiagnosticsChanged(second, new DiagnosticsChangedEventArgs(s_document, [raised], version: 7));

		// The first member computed its set for the text numbered 5, so the merged set describes that text too.
		Assert.AreEqual(5L, update!.Version);
		Assert.AreSequenceEqual([held, raised], update.Diagnostics);
	}

	[TestMethod]
	public void DiagnosticsChanged_WhenAMemberThatHoldsDiagnosticsStatesNoVersion_StatesNone()
	{
		Diagnostic held = Warning("held by the first");
		Diagnostic raised = Warning("raised by the second");

		StubFeatureProvider first = Member().Return("GetDiagnostics", new DiagnosticsSnapshot([held], version: null));
		StubFeatureProvider second = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		DiagnosticsChangedEventArgs? update = null;
		composite.DiagnosticsChanged += (_, eventArgs) => update = eventArgs;

		second.RaiseDiagnosticsChanged(second, new DiagnosticsChangedEventArgs(s_document, [raised], version: 7));

		Assert.IsNull(update!.Version);
	}

	[TestMethod]
	public void DiagnosticsChanged_AMemberThatHoldsNothingAndStatesNoVersion_SaysNothingAboutTheText()
	{
		StubFeatureProvider first = Member();
		StubFeatureProvider second = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		DiagnosticsChangedEventArgs? update = null;
		composite.DiagnosticsChanged += (_, eventArgs) => update = eventArgs;

		second.RaiseDiagnosticsChanged(second, new DiagnosticsChangedEventArgs(s_document, [Warning("raised by the second")], version: 7));

		Assert.AreEqual(7L, update!.Version);
	}

	[TestMethod]
	public void GetDiagnostics_JoinsTheMembersAndNamesTheOldestVersion()
	{
		Diagnostic fromFirst = Warning("from the first");
		Diagnostic fromSecond = Warning("from the second");

		StubFeatureProvider first = Member().Return("GetDiagnostics", new DiagnosticsSnapshot([fromFirst], version: 9));
		StubFeatureProvider second = Member().Return("GetDiagnostics", new DiagnosticsSnapshot([fromSecond], version: 6));

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		DiagnosticsSnapshot snapshot = composite.GetDiagnostics(s_document);

		Assert.AreSequenceEqual([fromFirst, fromSecond], snapshot.Diagnostics);
		Assert.AreEqual(6L, snapshot.Version);
	}

	[TestMethod]
	public void GetDiagnostics_WithoutAnyDiagnostics_IsEmptyWithoutAVersion()
	{
		using var composite = new CompositeLanguageServerFeatureProvider([Member(), Member()]);

		DiagnosticsSnapshot snapshot = composite.GetDiagnostics(s_document);

		Assert.IsEmpty(snapshot.Diagnostics);
		Assert.IsNull(snapshot.Version);
	}

	[TestMethod]
	public void SemanticTokens_ComeFromTheFirstMemberThatHoldsSome_AndTheEventCarriesThem()
	{
		var token = new SemanticToken(new TextRange(0, 3), "keyword", []);

		StubFeatureProvider first = Member();
		StubFeatureProvider second = Member().Return("GetSemanticTokens", new SemanticTokensSnapshot([token], version: 4));

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		SemanticTokensChangedEventArgs? update = null;
		composite.SemanticTokensChanged += (_, eventArgs) => update = eventArgs;

		second.RaiseSemanticTokensChanged(second, new SemanticTokensChangedEventArgs(s_document, [token], 4));

		Assert.AreSequenceEqual([token], composite.GetSemanticTokens(s_document).Tokens);
		Assert.AreSequenceEqual([token], update!.Tokens);
		Assert.AreEqual(4L, update.Version);
	}

	[TestMethod]
	public async Task RequestSemanticTokensForRangeAsync_HandsTheRangeToTheMembersThatOfferRangeTokens()
	{
		var seen = new List<(DocumentUri Document, TextRange Range)>();

		StubFeatureProvider ranged = Member(isAvailable: true, new LanguageServerFeatureProviderCapabilities { SupportsSemanticTokensRange = true })
			.Handle(
				"RequestSemanticTokensForRangeAsync",
				arguments =>
				{
					seen.Add(((DocumentUri)arguments[0]!, (TextRange)arguments[1]!));
					return Task.CompletedTask;
				}
			);

		StubFeatureProvider plain = Member(isAvailable: true);

		using var composite = new CompositeLanguageServerFeatureProvider([plain, ranged]);

		await composite.RequestSemanticTokensForRangeAsync(s_document, new TextRange(4, 12), TestContext.CancellationToken);

		Assert.AreEqual((s_document, new TextRange(4, 12)), Assert.ContainsSingle(seen));
		Assert.DoesNotContain("RequestSemanticTokensForRangeAsync", plain.Calls);
	}

	[TestMethod]
	public async Task GetCodeActionsAsync_ResolvesAndRunsThroughTheMemberThatOfferedTheAction()
	{
		var command = new CodeActionCommand("Fix", "second.fix");
		var offered = new CodeAction("Fix it", command: command);
		var resolved = new CodeAction("Fix it", edit: new WorkspaceEdit([]), command: command);

		StubFeatureProvider first = Member().Answer("ResolveAsync", new CodeAction("wrong")).Answer("TryRunAsync", true);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<CodeAction>>("GetCodeActionsAsync", [offered])
			.Answer("ResolveAsync", resolved)
			.Answer("TryRunAsync", true);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		IReadOnlyList<CodeAction> actions = await composite.GetCodeActionsAsync(
			new CodeActionRequest(s_document, "x", new TextRange(0, 1)),
			TestContext.CancellationToken
		);

		Assert.AreSame(offered, Assert.ContainsSingle(actions));

		CodeAction answer = await ((ICodeActionResolver)composite).ResolveAsync(offered, TestContext.CancellationToken);

		Assert.AreSame(resolved, answer);
		Assert.DoesNotContain("ResolveAsync", first.Calls);

		Assert.IsTrue(await ((ICodeActionCommandRunner)composite).TryRunAsync(command, TestContext.CancellationToken));
		Assert.DoesNotContain("TryRunAsync", first.Calls);
		Assert.Contains("TryRunAsync", second.Calls);
	}

	[TestMethod]
	public async Task GetCompletionItemsAsync_RunsTheCommandOfAnItemThroughTheMemberThatOfferedIt()
	{
		var command = new CodeActionCommand("Import", "second.import");

		StubFeatureProvider first = Member().Answer("TryRunAsync", true);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<CompletionItem>>("GetCompletionItemsAsync", [new CompletionItem("alpha") { Command = command }])
			.Answer("TryRunAsync", true);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		await composite.GetCompletionItemsAsync(new CompletionRequest(s_document, "x", 1), TestContext.CancellationToken);

		Assert.IsTrue(await ((ICodeActionCommandRunner)composite).TryRunAsync(command, TestContext.CancellationToken));
		Assert.DoesNotContain("TryRunAsync", first.Calls);
		Assert.Contains("TryRunAsync", second.Calls);
	}

	[TestMethod]
	public async Task TryRunAsync_ACommandNoMemberOffered_GoesToTheMembersInOrderUntilOneRunsIt()
	{
		StubFeatureProvider declining = Member().Answer("TryRunAsync", false);
		StubFeatureProvider running = Member().Answer("TryRunAsync", true);

		using var composite = new CompositeLanguageServerFeatureProvider([declining, running]);

		Assert.IsTrue(await ((ICodeActionCommandRunner)composite).TryRunAsync(new CodeActionCommand("Do", "x.do"), TestContext.CancellationToken));
		Assert.Contains("TryRunAsync", declining.Calls);
		Assert.Contains("TryRunAsync", running.Calls);
	}

	[TestMethod]
	public async Task ResolveAsync_AnActionNoMemberOffered_ComesBackFromTheMemberThatKnowsIt()
	{
		var rebuilt = new CodeAction("Fix it");
		var resolved = new CodeAction("Fix it", kind: "quickfix");

		StubFeatureProvider other = Member();
		StubFeatureProvider knowing = Member().Answer("ResolveAsync", resolved);

		using var composite = new CompositeLanguageServerFeatureProvider([other, knowing]);

		Assert.AreSame(resolved, await ((ICodeActionResolver)composite).ResolveAsync(rebuilt, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task PrepareRenameAsync_TakesTheFirstMemberThatFindsTheNameRenameable()
	{
		var preparation = new RenamePreparation(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 3)), "abc");

		StubFeatureProvider refusing = Member().Answer("PrepareRenameAsync", RenamePreparationResult.NotRenameable("A keyword."));
		StubFeatureProvider renaming = Member().Answer("PrepareRenameAsync", RenamePreparationResult.Renameable(preparation));

		using var composite = new CompositeLanguageServerFeatureProvider([refusing, renaming]);

		RenamePreparationResult answer = await composite.PrepareRenameAsync(
			new RenamePreparationRequest(s_document, "abc", 1),
			TestContext.CancellationToken
		);

		Assert.AreEqual(RenamePreparationOutcome.Renameable, answer.Outcome);
		Assert.AreSame(preparation, answer.Preparation);
	}

	[TestMethod]
	public async Task PrepareRenameAsync_NoMemberFindsTheNameRenameable_ReportsTheFirstAnswerThatIsNotUnsupported()
	{
		StubFeatureProvider unsupported = Member();
		StubFeatureProvider refusing = Member().Answer("PrepareRenameAsync", RenamePreparationResult.NotRenameable("A keyword."));

		using var composite = new CompositeLanguageServerFeatureProvider([unsupported, refusing]);

		RenamePreparationResult answer = await composite.PrepareRenameAsync(
			new RenamePreparationRequest(s_document, "abc", 1),
			TestContext.CancellationToken
		);

		Assert.AreEqual(RenamePreparationOutcome.NotRenameable, answer.Outcome);
		Assert.AreEqual("A keyword.", answer.Message);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_TakesTheEditOfTheFirstMemberThatHasOne_AndAsksNoMemberAfterIt()
	{
		var edit = new WorkspaceEdit([]);

		StubFeatureProvider nothing = RenamingMember().Answer("GetRenameEditsAsync", RenameResult.NothingToChange());
		StubFeatureProvider renaming = RenamingMember().Answer("GetRenameEditsAsync", RenameResult.Edited(edit));
		StubFeatureProvider later = RenamingMember().Answer("GetRenameEditsAsync", RenameResult.Edited(new WorkspaceEdit([])));

		using var composite = new CompositeLanguageServerFeatureProvider([nothing, renaming, later]);

		RenameResult answer = await composite.GetRenameEditsAsync(RenameRequestOf(), TestContext.CancellationToken);

		Assert.AreEqual(RenameOutcome.Edited, answer.Outcome);
		Assert.AreSame(edit, answer.Edit);
		Assert.IsEmpty(later.Calls);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_NoMemberHasAnEdit_ReportsTheFirstAnswerThatIsNotUnsupported()
	{
		StubFeatureProvider unsupported = RenamingMember();
		StubFeatureProvider rejecting = RenamingMember().Answer("GetRenameEditsAsync", RenameResult.Rejected("A keyword."));
		StubFeatureProvider nothing = RenamingMember().Answer("GetRenameEditsAsync", RenameResult.NothingToChange());

		using var composite = new CompositeLanguageServerFeatureProvider([unsupported, rejecting, nothing]);

		RenameResult answer = await composite.GetRenameEditsAsync(RenameRequestOf(), TestContext.CancellationToken);

		Assert.AreEqual(RenameResult.Rejected("A keyword."), answer);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_ARejectionOfALaterMember_IsNotMaskedByAnEarlierAnswerThatSaysNothing()
	{
		StubFeatureProvider failed = RenamingMember().Answer("GetRenameEditsAsync", RenameResult.Failed());
		StubFeatureProvider nothing = RenamingMember().Answer("GetRenameEditsAsync", RenameResult.NothingToChange());
		StubFeatureProvider rejecting = RenamingMember().Answer("GetRenameEditsAsync", RenameResult.Rejected("A keyword."));

		using var composite = new CompositeLanguageServerFeatureProvider([failed, nothing, rejecting]);

		Assert.AreEqual(
			RenameResult.Rejected("A keyword."),
			await composite.GetRenameEditsAsync(RenameRequestOf(), TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_ACanceledAnswer_EndsTheSearch()
	{
		StubFeatureProvider canceled = RenamingMember().Answer("GetRenameEditsAsync", RenameResult.Canceled());
		StubFeatureProvider later = RenamingMember().Answer("GetRenameEditsAsync", RenameResult.Edited(new WorkspaceEdit([])));

		using var composite = new CompositeLanguageServerFeatureProvider([canceled, later]);

		RenameResult answer = await composite.GetRenameEditsAsync(RenameRequestOf(), TestContext.CancellationToken);

		Assert.AreEqual(RenameResult.Canceled(), answer);
		Assert.IsEmpty(later.Calls);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_NoMemberRenames_IsUnsupported()
	{
		using var composite = new CompositeLanguageServerFeatureProvider([Member(isAvailable: true), RenamingMember()]);

		Assert.AreEqual(RenameResult.Unsupported(), await composite.GetRenameEditsAsync(RenameRequestOf(), TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task WillSaveDocumentAsync_MergesTheEditsOfTheMembersIntoOneEdit()
	{
		var firstEdit = new WorkspaceEdit([
			new TextDocumentEdit(s_document, [new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)), "a")]),
		]);

		var secondEdit = new WorkspaceEdit([
			new TextDocumentEdit(s_document, [new TextEdit(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 1)), "b")]),
		]);

		StubFeatureProvider first = Member().Answer<WorkspaceEdit?>("WillSaveDocumentAsync", firstEdit);
		StubFeatureProvider second = Member().Answer<WorkspaceEdit?>("WillSaveDocumentAsync", secondEdit);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		WorkspaceEdit? merged = await composite.WillSaveDocumentAsync(
			documentUri: s_document,
			documentText: "x",
			reason: DocumentSaveReason.Manual,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsNotNull(merged);
		Assert.AreSequenceEqual([.. firstEdit.Changes, .. secondEdit.Changes], merged.Changes);
	}

	[TestMethod]
	[DataRow(true, true, true)]
	[DataRow(true, false, false)]
	[DataRow(false, true, false)]
	[DataRow(false, false, false)]
	public async Task RestartServerAsync_RestartsEveryMemberAndIsReadyWhenEveryMemberIs(bool first, bool second, bool expected)
	{
		StubFeatureProvider firstMember = Member().Answer("RestartServerAsync", first);
		StubFeatureProvider secondMember = Member().Answer("RestartServerAsync", second);

		using var composite = new CompositeLanguageServerFeatureProvider([firstMember, secondMember]);

		Assert.AreEqual(expected, await composite.RestartServerAsync(TestContext.CancellationToken));
		Assert.Contains("RestartServerAsync", firstMember.Calls);
		Assert.Contains("RestartServerAsync", secondMember.Calls);
	}

	[TestMethod]
	public async Task RestartServerAsync_AMemberThatThrows_CountsAsNotReadyAndHidesNothingOfTheOther()
	{
		StubFeatureProvider broken = Member().Fail("RestartServerAsync", new InvalidOperationException("The member failed."));
		StubFeatureProvider healthy = Member().Answer("RestartServerAsync", true);

		using var logger = new RecordingLogger();
		using var composite = new CompositeLanguageServerFeatureProvider([broken, healthy], logger: logger);

		Assert.IsFalse(await composite.RestartServerAsync(TestContext.CancellationToken));
		Assert.Contains("RestartServerAsync", healthy.Calls);
		Assert.IsTrue(logger.HasEntryAtLeast(Microsoft.Extensions.Logging.LogLevel.Warning));
	}

	[TestMethod]
	public async Task RestartServerAsync_AMemberWithoutTheLifecycleTarget_IsLeftAlone()
	{
		StubFeatureProvider ready = Member().Answer("RestartServerAsync", true);

		using var composite = new CompositeLanguageServerFeatureProvider([new PlainMember(), ready]);

		Assert.IsTrue(await composite.RestartServerAsync(TestContext.CancellationToken));
		Assert.Contains("RestartServerAsync", ready.Calls);
	}

	[TestMethod]
	public async Task RestartServerAsync_WithOnlyMembersWithoutTheLifecycleTarget_IsNotReady()
	{
		using var composite = new CompositeLanguageServerFeatureProvider([new PlainMember()]);

		Assert.IsFalse(await composite.RestartServerAsync(TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task SetTraceAsync_AMemberWithoutTheLifecycleTarget_IsLeftAloneAndTheOtherIsTold()
	{
		StubFeatureProvider member = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([new PlainMember(), member]);

		await composite.SetTraceAsync(ServerTraceMode.Messages, TestContext.CancellationToken);

		Assert.Contains("SetTraceAsync", member.Calls);
	}

	[TestMethod]
	public async Task DisposeAsync_DisposesAMemberThatOverridesOnlyDispose()
	{
		var member = new PlainMember();
		var composite = new CompositeLanguageServerFeatureProvider([member]);

		await composite.DisposeAsync();

		Assert.AreEqual(1, member.DisposeCount);
	}

	[TestMethod]
	public async Task RestartServerAsync_WithoutAMember_IsNotReady()
	{
		using var composite = new CompositeLanguageServerFeatureProvider([]);

		Assert.IsFalse(await composite.RestartServerAsync(TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task SetTraceAsync_TellsEveryMemberTheLevelEvenWhenOneThrows()
	{
		StubFeatureProvider broken = Member().Fail("SetTraceAsync", new InvalidOperationException("The member failed."));
		StubFeatureProvider healthy = Member();
		ServerTraceMode? received = null;

		healthy.Handle(
			"SetTraceAsync",
			arguments =>
			{
				received = (ServerTraceMode)arguments[0]!;
				return Task.CompletedTask;
			}
		);

		using var composite = new CompositeLanguageServerFeatureProvider([broken, healthy], logger: new RecordingLogger());

		await composite.SetTraceAsync(ServerTraceMode.Verbose, TestContext.CancellationToken);

		Assert.AreEqual(ServerTraceMode.Verbose, received);
	}

	[TestMethod]
	public async Task SetTraceAsync_WithAnUndefinedLevel_Throws()
	{
		StubFeatureProvider member = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([member]);

		await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => composite.SetTraceAsync((ServerTraceMode)99, TestContext.CancellationToken));
		Assert.DoesNotContain("SetTraceAsync", member.Calls);
	}

	[TestMethod]
	public async Task AddWorkspaceFolderAsync_TellsEveryMemberAndReportsAppliedWhenOneTookTheFolder()
	{
		StubFeatureProvider refusing = Member();
		StubFeatureProvider taking = Member().Answer("AddWorkspaceFolderAsync", WorkspaceFolderChangeOutcome.Applied);

		using var composite = new CompositeLanguageServerFeatureProvider([refusing, taking]);

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Applied, await composite.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, TestContext.CancellationToken));
		Assert.Contains("AddWorkspaceFolderAsync", refusing.Calls);
		Assert.Contains("AddWorkspaceFolderAsync", taking.Calls);
	}

	[TestMethod]
	[DataRow(WorkspaceFolderChangeOutcome.Applied, WorkspaceFolderChangeOutcome.Unavailable, WorkspaceFolderChangeOutcome.Applied)]
	[DataRow(WorkspaceFolderChangeOutcome.Unchanged, WorkspaceFolderChangeOutcome.Applied, WorkspaceFolderChangeOutcome.Applied)]
	[DataRow(WorkspaceFolderChangeOutcome.Canceled, WorkspaceFolderChangeOutcome.Applied, WorkspaceFolderChangeOutcome.Applied)]
	[DataRow(WorkspaceFolderChangeOutcome.Canceled, WorkspaceFolderChangeOutcome.Unchanged, WorkspaceFolderChangeOutcome.Canceled)]
	[DataRow(WorkspaceFolderChangeOutcome.Unchanged, WorkspaceFolderChangeOutcome.Unavailable, WorkspaceFolderChangeOutcome.Unchanged)]
	[DataRow(WorkspaceFolderChangeOutcome.Unavailable, WorkspaceFolderChangeOutcome.Unavailable, WorkspaceFolderChangeOutcome.Unavailable)]
	public async Task WorkspaceFolderMembers_CombineTheOutcomesOfTheMembers(
		WorkspaceFolderChangeOutcome first,
		WorkspaceFolderChangeOutcome second,
		WorkspaceFolderChangeOutcome expected
	)
	{
		StubFeatureProvider firstMember = Member().Answer("AddWorkspaceFolderAsync", first).Answer("RemoveWorkspaceFolderAsync", first);
		StubFeatureProvider secondMember = Member().Answer("AddWorkspaceFolderAsync", second).Answer("RemoveWorkspaceFolderAsync", second);

		using var composite = new CompositeLanguageServerFeatureProvider([firstMember, secondMember]);

		Assert.AreEqual(expected, await composite.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, TestContext.CancellationToken));
		Assert.AreEqual(expected, await composite.RemoveWorkspaceFolderAsync(TestPaths.SecondaryRoot, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task WorkspaceFolderMembers_AMemberThatFails_CountsAsUnavailableAndTheOtherStillDecides()
	{
		StubFeatureProvider failing = Member().Fail("AddWorkspaceFolderAsync", new InvalidOperationException("The member failed."));
		StubFeatureProvider unchanged = Member().Answer("AddWorkspaceFolderAsync", WorkspaceFolderChangeOutcome.Unchanged);

		using var alone = new CompositeLanguageServerFeatureProvider([failing]);
		using var together = new CompositeLanguageServerFeatureProvider([failing, unchanged]);

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Unavailable, await alone.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, TestContext.CancellationToken));
		Assert.AreEqual(WorkspaceFolderChangeOutcome.Unchanged, await together.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, TestContext.CancellationToken));
	}

	[TestMethod]
	[DataRow(false, DisplayName = "A member that throws")]
	[DataRow(true, DisplayName = "A member that returns a canceled task")]
	public async Task WorkspaceFolderMembers_AMemberThatEndsWithTheCancellationOfTheCaller_CountsAsCanceledAndDoesNotThrow(bool returnsACanceledTask)
	{
		foreach (bool remove in new[] { false, true })
		{
			using var aloneCancellation = new CancellationTokenSource();
			using var alone = new CompositeLanguageServerFeatureProvider([CancelingMember(aloneCancellation, returnsACanceledTask)]);

			Assert.AreEqual(WorkspaceFolderChangeOutcome.Canceled, await ChangeFolderAsync(alone, remove, aloneCancellation.Token));

			// A member that applied the change keeps the result, as it does against a member that reports Canceled.
			StubFeatureProvider taking = Member()
				.Answer("AddWorkspaceFolderAsync", WorkspaceFolderChangeOutcome.Applied)
				.Answer("RemoveWorkspaceFolderAsync", WorkspaceFolderChangeOutcome.Applied);

			using var togetherCancellation = new CancellationTokenSource();
			using var together = new CompositeLanguageServerFeatureProvider([CancelingMember(togetherCancellation, returnsACanceledTask), taking]);

			Assert.AreEqual(WorkspaceFolderChangeOutcome.Applied, await ChangeFolderAsync(together, remove, togetherCancellation.Token));
		}
	}

	[TestMethod]
	public async Task WorkspaceFolderMembers_WithATokenCanceledBeforeTheCall_ReportCanceledWithoutAskingAMember()
	{
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		StubFeatureProvider taking = Member()
			.Answer("AddWorkspaceFolderAsync", WorkspaceFolderChangeOutcome.Applied)
			.Answer("RemoveWorkspaceFolderAsync", WorkspaceFolderChangeOutcome.Applied);

		using var composite = new CompositeLanguageServerFeatureProvider([taking]);

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Canceled, await composite.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, cancellation.Token));
		Assert.AreEqual(WorkspaceFolderChangeOutcome.Canceled, await composite.RemoveWorkspaceFolderAsync(TestPaths.SecondaryRoot, cancellation.Token));
		Assert.DoesNotContain("AddWorkspaceFolderAsync", taking.Calls);
		Assert.DoesNotContain("RemoveWorkspaceFolderAsync", taking.Calls);
	}

	[TestMethod]
	[DataRow("relative/folder", DisplayName = "A relative path")]
	[DataRow(" ", DisplayName = "A blank path")]
	public async Task WorkspaceFolderMembers_ForAPathThatNamesNoFolder_ThrowBeforeAskingAMember(string folderPath)
	{
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		StubFeatureProvider taking = Member()
			.Answer("AddWorkspaceFolderAsync", WorkspaceFolderChangeOutcome.Applied)
			.Answer("RemoveWorkspaceFolderAsync", WorkspaceFolderChangeOutcome.Applied);

		using var composite = new CompositeLanguageServerFeatureProvider([taking]);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() => composite.AddWorkspaceFolderAsync(folderPath, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => composite.RemoveWorkspaceFolderAsync(folderPath, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => composite.AddWorkspaceFolderAsync(folderPath, cancellation.Token));

		Assert.DoesNotContain("AddWorkspaceFolderAsync", taking.Calls);
		Assert.DoesNotContain("RemoveWorkspaceFolderAsync", taking.Calls);
	}

	private static Task<WorkspaceFolderChangeOutcome> ChangeFolderAsync(
		CompositeLanguageServerFeatureProvider composite,
		bool remove,
		CancellationToken cancellationToken
	) =>
		remove
			? composite.RemoveWorkspaceFolderAsync(TestPaths.SecondaryRoot, cancellationToken)
			: composite.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, cancellationToken);

	// The member cancels the token of the caller while it runs, then ends with that cancellation as an await on the token would.
	private static StubFeatureProvider CancelingMember(CancellationTokenSource cancellation, bool returnsACanceledTask)
	{
		object? Cancel(object?[] arguments)
		{
			cancellation.Cancel();

			return returnsACanceledTask
				? Task.FromCanceled<WorkspaceFolderChangeOutcome>(cancellation.Token)
				: throw new OperationCanceledException(cancellation.Token);
		}

		return Member().Handle("AddWorkspaceFolderAsync", Cancel).Handle("RemoveWorkspaceFolderAsync", Cancel);
	}

	[TestMethod]
	public async Task Request_AMemberThatIsAvailableAndLacksTheFeature_IsNotAsked_AndOneThatIsNotAvailableIs()
	{
		StubFeatureProvider lacking = Member(isAvailable: true, new LanguageServerFeatureProviderCapabilities { SupportsHover = false });
		StubFeatureProvider offering = Member(isAvailable: true, new LanguageServerFeatureProviderCapabilities { SupportsHover = true });
		StubFeatureProvider starting = Member(isAvailable: false);

		using var composite = new CompositeLanguageServerFeatureProvider([lacking, offering, starting]);

		await composite.GetHoverAsync(new HoverRequest(s_document, "x", 0), TestContext.CancellationToken);

		Assert.DoesNotContain("GetHoverAsync", lacking.Calls);
		Assert.Contains("GetHoverAsync", offering.Calls);
		Assert.Contains("GetHoverAsync", starting.Calls);
	}

	[TestMethod]
	public async Task Serves_ARulePerMember_SendsADocumentOnlyToTheMembersThatServeIt()
	{
		StubFeatureProvider code = Member();
		StubFeatureProvider other = Member();

		using var composite = new CompositeLanguageServerFeatureProvider(
			[code, other],

			new CompositeLanguageServerFeatureProviderOptions
			{
				Serves = (member, document) => ReferenceEquals(member, code) ? Extension(document) == ".test" : Extension(document) == ".other",
			}
		);

		composite.OpenDocument(s_document, "x", 1);
		composite.OpenDocument(s_otherDocument, "y", 1);

		await composite.GetHoverAsync(new HoverRequest(s_otherDocument, "y", 0), TestContext.CancellationToken);

		Assert.AreSequenceEqual(["OpenDocument"], code.Calls);
		Assert.AreSequenceEqual(["OpenDocument", "GetHoverAsync"], other.Calls);
	}

	[TestMethod]
	public void RenameDocument_FollowsADocumentFromOneServerToAnother()
	{
		StubFeatureProvider code = Member();
		StubFeatureProvider other = Member();
		StubFeatureProvider both = Member();

		using var composite = new CompositeLanguageServerFeatureProvider(
			[code, other, both],

			new CompositeLanguageServerFeatureProviderOptions
			{
				Serves = (member, document) =>
					ReferenceEquals(member, both)
					|| (ReferenceEquals(member, code) && Extension(document) == ".test")
					|| (ReferenceEquals(member, other) && Extension(document) == ".other"),
			}
		);

		composite.RenameDocument(oldDocumentUri: s_document, newDocumentUri: s_otherDocument, documentText: "x", documentVersion: 2);

		Assert.AreSequenceEqual(["CloseDocument"], code.Calls);
		Assert.AreSequenceEqual(["OpenDocument"], other.Calls);
		Assert.AreSequenceEqual(["RenameDocument"], both.Calls);
	}

	[TestMethod]
	public void Capabilities_AreTheUnionOfTheMembersOfEveryFlagAndList()
	{
		PropertyInfo[] flags =
		[
			.. typeof(LanguageServerFeatureProviderCapabilities).GetProperties().Where(static property => property.PropertyType == typeof(bool)),
		];

		PropertyInfo[] lists =
		[
			.. typeof(LanguageServerFeatureProviderCapabilities)
				.GetProperties()
				.Where(static property => property.PropertyType == typeof(IReadOnlyList<string>)),
		];

		Assert.IsNotEmpty(flags);
		Assert.IsNotEmpty(lists);

		foreach (PropertyInfo flag in flags)
		{
			var one = new LanguageServerFeatureProviderCapabilities();
			flag.SetValue(one, true);

			using var composite = new CompositeLanguageServerFeatureProvider([
				Member(isAvailable: true, LanguageServerFeatureProviderCapabilities.None),
				Member(isAvailable: true, one),
			]);

			LanguageServerFeatureProviderCapabilities union = composite.Capabilities;

			Assert.IsTrue((bool)flag.GetValue(union)!, $"{flag.Name} must be set when a member sets it.");

			foreach (PropertyInfo other in flags.Where(property => property != flag))
				Assert.IsFalse((bool)other.GetValue(union)!, $"{other.Name} must stay unset when only {flag.Name} is set.");
		}

		foreach (PropertyInfo list in lists)
		{
			var first = new LanguageServerFeatureProviderCapabilities();
			var second = new LanguageServerFeatureProviderCapabilities();

			list.SetValue(first, (IReadOnlyList<string>)[".", "("]);
			list.SetValue(second, (IReadOnlyList<string>)["(", ":"]);

			using var composite = new CompositeLanguageServerFeatureProvider([Member(isAvailable: true, first), Member(isAvailable: true, second)]);

			Assert.AreSequenceEqual(
				[".", "(", ":"],
				(IReadOnlyList<string>)list.GetValue(composite.Capabilities)!,
				$"{list.Name} must join the lists without a repeat."
			);
		}
	}

	[TestMethod]
	public void IsAvailable_IsTrueWhileAMemberIs_AndTheEventsAreForwardedWithTheCompositeAsSender()
	{
		StubFeatureProvider down = Member();
		StubFeatureProvider up = Member(isAvailable: true);

		using var composite = new CompositeLanguageServerFeatureProvider([down, up]);

		Assert.IsTrue(composite.IsAvailable);

		var senders = new List<object?>();

		composite.CapabilitiesChanged += (sender, _) => senders.Add(sender);
		composite.StartupFailed += (sender, _) => senders.Add(sender);

		composite.WorkspaceFileWatchFailed += (sender, _) => senders.Add(sender);

		up.RaiseCapabilitiesChanged(up);
		up.RaiseStartupFailed(up, new StartupFailedEventArgs(new StartupFailure("StartFailed", "It failed.", isPersistent: false)));
		up.RaiseWorkspaceFileWatchFailed(up, new WorkspaceFileWatchFailedEventArgs(new WorkspaceFileWatchFailure("FileWatchFailed", "It failed.")));

		Assert.HasCount(3, senders);
		Assert.IsTrue(senders.All(sender => ReferenceEquals(sender, composite)));

		up.IsAvailable = false;

		Assert.IsFalse(composite.IsAvailable);
	}

	[TestMethod]
	public async Task Dispose_DisposesEachMemberOnceAndLeavesTheirEvents_AndTheRequestsAnswerTheirFallback()
	{
		StubFeatureProvider first = Member();
		StubFeatureProvider second = Member();

		var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		Assert.IsTrue(first.HasSubscribers);

		composite.Dispose();
		composite.Dispose();

		await composite.DisposeAsync();

		Assert.AreEqual(1, first.DisposeCount);
		Assert.AreEqual(1, second.DisposeCount);
		Assert.IsFalse(first.HasSubscribers);
		Assert.IsEmpty(await composite.GetCompletionItemsAsync(new CompletionRequest(s_document, "x", 1), TestContext.CancellationToken));
		Assert.DoesNotContain("GetCompletionItemsAsync", first.Calls);
	}

	[TestMethod]
	public async Task Dispose_AMemberThatFailsToDispose_IsLoggedAndTheOthersAreStillDisposed()
	{
		StubFeatureProvider failing = Member();
		StubFeatureProvider healthy = Member();

		failing.DisposeFailure = new InvalidOperationException("It cannot dispose.");

		using var logger = new RecordingLogger();

		await using (new CompositeLanguageServerFeatureProvider([failing, healthy], logger: logger)) { }

		Assert.AreEqual(1, healthy.DisposeCount);
		Assert.IsTrue(logger.HasEntryAtLeast(Microsoft.Extensions.Logging.LogLevel.Warning));
	}

	[TestMethod]
	public void Constructor_ANullProviderOrTheSameProviderTwice_Throws()
	{
		StubFeatureProvider member = Member();

		Assert.ThrowsExactly<ArgumentNullException>(() => new CompositeLanguageServerFeatureProvider(null!));
		Assert.ThrowsExactly<ArgumentException>(() => new CompositeLanguageServerFeatureProvider([member, null!]));
		Assert.ThrowsExactly<ArgumentException>(() => new CompositeLanguageServerFeatureProvider([member, member]));
	}

	[TestMethod]
	public void Constructor_WhenItThrows_DisposesNoMember()
	{
		StubFeatureProvider member = Member();

		Assert.ThrowsExactly<ArgumentException>(() => new CompositeLanguageServerFeatureProvider([member, null!]));
		Assert.ThrowsExactly<ArgumentException>(() => new CompositeLanguageServerFeatureProvider([member, member]));

		Assert.AreEqual(0, member.DisposeCount);
	}

	[TestMethod]
	public async Task Requests_WithoutARequest_Throw()
	{
		StubFeatureProvider member = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([member]);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => composite.GetCompletionItemsAsync(null!, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => composite.GetHoverAsync(null!, TestContext.CancellationToken));

		Assert.ThrowsExactly<ArgumentNullException>(() => composite.OpenDocument(null!, "x"));
	}

	private static StubFeatureProvider FormattingMember() =>
		Member(isAvailable: true, new LanguageServerFeatureProviderCapabilities { SupportsFormatting = true });

	private static FormattingRequest FormattingRequestOf() => new(s_document, "abc", new FormattingOptions());

	private static StubFeatureProvider RenamingMember() =>
		Member(isAvailable: true, new LanguageServerFeatureProviderCapabilities { SupportsRename = true });

	private static RenameRequest RenameRequestOf() => new(s_document, "abc", symbolOffset: 1, newName: "renamed");

	// A member that serves nothing and implements no lifecycle target, which overrides only the synchronous disposal.
	private sealed class PlainMember : LanguageServerFeatureProviderBase
	{
		internal int DisposeCount { get; private set; }

		public override void Dispose()
		{
			DisposeCount++;
			base.Dispose();
		}
	}

	private static StubFeatureProvider Member(bool isAvailable = false, LanguageServerFeatureProviderCapabilities? capabilities = null) =>
		new() { IsAvailable = isAvailable, Capabilities = capabilities ?? LanguageServerFeatureProviderCapabilities.None };

	private static string Extension(DocumentUri document) => Path.GetExtension(document.LocalPath) ?? string.Empty;

	private static Diagnostic Warning(string message) => new(DiagnosticSeverity.Warning, message, new TextRange(0, 1));
}
