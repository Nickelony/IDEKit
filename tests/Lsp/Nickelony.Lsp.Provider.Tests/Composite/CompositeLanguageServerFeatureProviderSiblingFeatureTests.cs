using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how the composite routes the features that the aggregate contract holds
/// beside the first-class ones: the annotations, the linked editing, the hierarchies, the workspace symbol stream,
/// the readiness and the sources.
/// </summary>
[TestClass]
public sealed class CompositeLanguageServerFeatureProviderSiblingFeatureTests
{
	private static readonly DocumentUri s_document = TestDocumentUris.Of(TestPaths.Script("a.test"));
	private static readonly DocumentUri s_otherDocument = TestDocumentUris.Of(TestPaths.Script("b.other"));

	private static readonly TextRange s_range = new(0, 3);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task GetInlayHintsAsync_JoinsTheHintsOfTheMembersInMemberOrder_AndNoAnswerIsNull()
	{
		StubFeatureProvider first = Member().Answer<IReadOnlyList<InlayHint>?>("GetInlayHintsAsync", [new InlayHint(1, "a:")]);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<InlayHint>?>("GetInlayHintsAsync", [new InlayHint(2, "b:"), new InlayHint(3, "c:")]);

		var request = new InlayHintRequest(s_document, "abc", s_range);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		IReadOnlyList<InlayHint>? hints = await composite.GetInlayHintsAsync(request, TestContext.CancellationToken);

		Assert.IsNotNull(hints);
		Assert.AreSequenceEqual(["a:", "b:", "c:"], hints.Select(hint => hint.Label));

		using var silent = new CompositeLanguageServerFeatureProvider([Member(), Member()]);

		Assert.IsNull(await silent.GetInlayHintsAsync(request, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task GetInlayHintsAsync_AnAvailableMemberWithoutTheFeature_IsNotAsked()
	{
		StubFeatureProvider lacking = Member(isAvailable: true);
		StubFeatureProvider offering = Member(isAvailable: true, new LanguageServerFeatureProviderCapabilities { SupportsInlayHints = true });

		using var composite = new CompositeLanguageServerFeatureProvider([lacking, offering]);

		await composite.GetInlayHintsAsync(new InlayHintRequest(s_document, "abc", s_range), TestContext.CancellationToken);

		Assert.DoesNotContain("GetInlayHintsAsync", lacking.Calls);
		Assert.Contains("GetInlayHintsAsync", offering.Calls);
	}

	[TestMethod]
	public async Task GetInlineCompletionsAsync_JoinsTheSuggestionsOfTheMembersInMemberOrder()
	{
		StubFeatureProvider first = Member()
			.Answer<IReadOnlyList<InlineCompletionItem>?>("GetInlineCompletionsAsync", [new InlineCompletionItem("one")]);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<InlineCompletionItem>?>("GetInlineCompletionsAsync", [new InlineCompletionItem("two")]);

		StubFeatureProvider mute = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([first, mute, second]);

		IReadOnlyList<InlineCompletionItem>? items = await composite.GetInlineCompletionsAsync(
			new InlineCompletionRequest(s_document, "abc", 3),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(items);
		Assert.AreSequenceEqual(["one", "two"], items.Select(item => item.InsertText));
	}

	[TestMethod]
	public async Task GetCodeLensesAsync_JoinsTheLensesOfTheMembersInMemberOrder_AndAThrowingMemberHidesNothing()
	{
		StubFeatureProvider broken = Member().Fail("GetCodeLensesAsync", new InvalidOperationException("The member failed."));
		StubFeatureProvider first = Member().Answer<IReadOnlyList<CodeLens>?>("GetCodeLensesAsync", [new CodeLens(s_range, "1 reference")]);
		StubFeatureProvider second = Member().Answer<IReadOnlyList<CodeLens>?>("GetCodeLensesAsync", [new CodeLens(s_range, "2 references")]);

		using var composite = new CompositeLanguageServerFeatureProvider([broken, first, second]);

		IReadOnlyList<CodeLens>? lenses = await composite.GetCodeLensesAsync(new CodeLensRequest(s_document, "abc"), TestContext.CancellationToken);

		Assert.IsNotNull(lenses);
		Assert.AreSequenceEqual(["1 reference", "2 references"], lenses.Select(lens => lens.Title));
	}

	[TestMethod]
	public async Task GetDocumentColorsAsync_JoinsTheColorsOfTheMembersInMemberOrder()
	{
		var firstRange = new TextRange(0, 3);
		var secondRange = new TextRange(4, 3);

		StubFeatureProvider first = Member()
			.Answer<IReadOnlyList<DocumentColor>?>("GetDocumentColorsAsync", [new DocumentColor(firstRange, default)]);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<DocumentColor>?>("GetDocumentColorsAsync", [new DocumentColor(secondRange, default)]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		IReadOnlyList<DocumentColor>? colors = await composite.GetDocumentColorsAsync(
			new DocumentColorRequest(s_document, "abc abc"),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(colors);
		Assert.AreSequenceEqual([firstRange, secondRange], colors.Select(color => color.Range));
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_GoesToTheMemberThatListedTheRange()
	{
		var firstRange = new TextRange(0, 3);
		var secondRange = new TextRange(4, 3);

		StubFeatureProvider first = Member()
			.Answer<IReadOnlyList<DocumentColor>?>("GetDocumentColorsAsync", [new DocumentColor(firstRange, default)])
			.Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", [Presentation("first")]);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<DocumentColor>?>("GetDocumentColorsAsync", [new DocumentColor(secondRange, default)])
			.Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", [Presentation("second")]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		await composite.GetDocumentColorsAsync(new DocumentColorRequest(s_document, "abc abc"), TestContext.CancellationToken);

		IReadOnlyList<ColorPresentation> presentations = await composite.GetColorPresentationsAsync(
			new ColorPresentationRequest(documentUri: s_document, documentText: "abc abc", range: secondRange, color: default),
			TestContext.CancellationToken
		);

		Assert.AreEqual("second", Assert.ContainsSingle(presentations).Label);
		Assert.DoesNotContain("GetColorPresentationsAsync", first.Calls);
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_ARangeNoMemberListed_GoesToTheMembersInOrderUntilOneAnswers()
	{
		StubFeatureProvider mute = Member();
		StubFeatureProvider answering = Member().Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", [Presentation("late")]);

		using var composite = new CompositeLanguageServerFeatureProvider([mute, answering]);

		IReadOnlyList<ColorPresentation> presentations = await composite.GetColorPresentationsAsync(
			new ColorPresentationRequest(documentUri: s_document, documentText: "abc", range: s_range, color: default),
			TestContext.CancellationToken
		);

		Assert.AreEqual("late", Assert.ContainsSingle(presentations).Label);
		Assert.Contains("GetColorPresentationsAsync", mute.Calls);
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_AfterTheDocumentClosed_ForgetsTheOwner()
	{
		StubFeatureProvider first = Member()
			.Answer<IReadOnlyList<DocumentColor>?>("GetDocumentColorsAsync", [new DocumentColor(s_range, default)])
			.Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", []);

		StubFeatureProvider second = Member().Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", [Presentation("second")]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		await composite.GetDocumentColorsAsync(new DocumentColorRequest(s_document, "abc"), TestContext.CancellationToken);
		composite.CloseDocument(s_document);

		IReadOnlyList<ColorPresentation> presentations = await composite.GetColorPresentationsAsync(
			new ColorPresentationRequest(documentUri: s_document, documentText: "abc", range: s_range, color: default),
			TestContext.CancellationToken
		);

		Assert.AreEqual("second", Assert.ContainsSingle(presentations).Label);
	}

	[TestMethod]
	public async Task GetLinkedEditingRangesAsync_TakesTheFirstMemberThatAnswersAndAsksNoOtherAfterIt()
	{
		var ranges = new LinkedEditingRanges([new TextRange(0, 1), new TextRange(2, 3)]);

		StubFeatureProvider mute = Member();
		StubFeatureProvider answering = Member().Answer<LinkedEditingRanges?>("GetLinkedEditingRangesAsync", ranges);

		StubFeatureProvider later = Member()
			.Answer<LinkedEditingRanges?>("GetLinkedEditingRangesAsync", new LinkedEditingRanges([new TextRange(5, 6), new TextRange(7, 8)]));

		using var composite = new CompositeLanguageServerFeatureProvider([mute, answering, later]);

		LinkedEditingRanges? answer = await composite.GetLinkedEditingRangesAsync(
			new LinkedEditingRangeRequest(s_document, "a a", 0),
			TestContext.CancellationToken
		);

		Assert.AreSame(ranges, answer);
		Assert.DoesNotContain("GetLinkedEditingRangesAsync", later.Calls);
	}

	[TestMethod]
	public async Task GetInlineValuesAsync_JoinsTheValuesOfTheMembersInMemberOrder()
	{
		StubFeatureProvider first = Member()
			.Answer<IReadOnlyList<InlineValue>?>("GetInlineValuesAsync", [new InlineValue(s_range, InlineValueKind.Text, "1")]);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<InlineValue>?>("GetInlineValuesAsync", [new InlineValue(s_range, InlineValueKind.Text, "2")]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		IReadOnlyList<InlineValue>? values = await composite.GetInlineValuesAsync(
			new InlineValueRequest(documentUri: s_document, documentText: "abc", range: s_range, context: new InlineValueContext(1, s_range)),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(values);
		Assert.AreSequenceEqual(["1", "2"], values.Select(value => value.Text));
	}

	[TestMethod]
	public async Task PrepareCallHierarchyAsync_TakesTheFirstMemberThatHasItems_AndExpandsThroughThatMember()
	{
		HierarchyItem root = Item("root");
		HierarchyItem caller = Item("caller");

		StubFeatureProvider mute = Member();

		StubFeatureProvider owner = Member()
			.Answer<IReadOnlyList<HierarchyItem>>("PrepareCallHierarchyAsync", [root])
			.Answer<IReadOnlyList<HierarchyCall>?>("GetIncomingCallsAsync", [new HierarchyCall(caller, [])])
			.Answer<IReadOnlyList<HierarchyCall>?>("GetOutgoingCallsAsync", []);

		StubFeatureProvider later = Member().Answer<IReadOnlyList<HierarchyItem>>("PrepareCallHierarchyAsync", [Item("other")]);

		using var composite = new CompositeLanguageServerFeatureProvider([mute, owner, later]);

		IReadOnlyList<HierarchyItem> prepared = await composite.PrepareCallHierarchyAsync(
			new HierarchyRequest(s_document, "abc", 0),
			TestContext.CancellationToken
		);

		Assert.AreSame(root, Assert.ContainsSingle(prepared));
		Assert.DoesNotContain("PrepareCallHierarchyAsync", later.Calls);

		IReadOnlyList<HierarchyCall>? incoming = await composite.GetIncomingCallsAsync(root, TestContext.CancellationToken);
		IReadOnlyList<HierarchyCall>? outgoing = await composite.GetOutgoingCallsAsync(root, TestContext.CancellationToken);

		Assert.AreSame(caller, Assert.ContainsSingle(incoming!).Item);
		Assert.IsEmpty(outgoing!);
		Assert.DoesNotContain("GetIncomingCallsAsync", mute.Calls);
		Assert.DoesNotContain("GetIncomingCallsAsync", later.Calls);
	}

	[TestMethod]
	public async Task GetIncomingCallsAsync_TheItemOfAnAnswer_ExpandsThroughTheMemberThatAnsweredIt()
	{
		HierarchyItem root = Item("root");
		HierarchyItem caller = Item("caller");
		HierarchyItem grandCaller = Item("grandCaller");

		StubFeatureProvider other = Member().Answer<IReadOnlyList<HierarchyItem>>("PrepareCallHierarchyAsync", []);

		StubFeatureProvider owner = Member()
			.Answer<IReadOnlyList<HierarchyItem>>("PrepareCallHierarchyAsync", [root])
			.Handle(
				"GetIncomingCallsAsync",

				arguments =>
					Task.FromResult<IReadOnlyList<HierarchyCall>?>(
						ReferenceEquals(arguments[0], root) ? [new HierarchyCall(caller, [])] : [new HierarchyCall(grandCaller, [])]
					)
			);

		using var composite = new CompositeLanguageServerFeatureProvider([other, owner]);

		await composite.PrepareCallHierarchyAsync(new HierarchyRequest(s_document, "abc", 0), TestContext.CancellationToken);
		await composite.GetIncomingCallsAsync(root, TestContext.CancellationToken);

		IReadOnlyList<HierarchyCall>? next = await composite.GetIncomingCallsAsync(caller, TestContext.CancellationToken);

		Assert.AreSame(grandCaller, Assert.ContainsSingle(next!).Item);
		Assert.DoesNotContain("GetIncomingCallsAsync", other.Calls);
	}

	[TestMethod]
	public async Task GetIncomingCallsAsync_AnItemNoMemberListed_GoesToTheMembersThatServeItsDocumentUntilOneAnswers()
	{
		HierarchyItem foreign = Item("foreign", s_document);

		StubFeatureProvider other = Member();

		StubFeatureProvider answering = Member()
			.Answer<IReadOnlyList<HierarchyCall>?>("GetIncomingCallsAsync", [new HierarchyCall(Item("caller"), [])]);

		using var composite = new CompositeLanguageServerFeatureProvider(
			[other, answering],
			new CompositeLanguageServerFeatureProviderOptions { Serves = (_, _) => true }
		);

		IReadOnlyList<HierarchyCall>? calls = await composite.GetIncomingCallsAsync(foreign, TestContext.CancellationToken);

		Assert.IsNotNull(calls);
		Assert.HasCount(1, calls);
		Assert.Contains("GetIncomingCallsAsync", other.Calls);
	}

	[TestMethod]
	public async Task PrepareTypeHierarchyAsync_TakesTheFirstMemberThatHasItems_AndExpandsThroughThatMember()
	{
		HierarchyItem root = Item("root");
		HierarchyItem parent = Item("parent");
		HierarchyItem child = Item("child");

		StubFeatureProvider mute = Member();

		StubFeatureProvider owner = Member()
			.Answer<IReadOnlyList<HierarchyItem>>("PrepareTypeHierarchyAsync", [root])
			.Answer<IReadOnlyList<HierarchyItem>?>("GetSupertypesAsync", [parent])
			.Answer<IReadOnlyList<HierarchyItem>?>("GetSubtypesAsync", [child]);

		using var composite = new CompositeLanguageServerFeatureProvider([mute, owner]);

		await composite.PrepareTypeHierarchyAsync(new HierarchyRequest(s_document, "abc", 0), TestContext.CancellationToken);

		IReadOnlyList<HierarchyItem>? supertypes = await composite.GetSupertypesAsync(root, TestContext.CancellationToken);
		IReadOnlyList<HierarchyItem>? subtypes = await composite.GetSubtypesAsync(root, TestContext.CancellationToken);

		Assert.AreSame(parent, Assert.ContainsSingle(supertypes!));
		Assert.AreSame(child, Assert.ContainsSingle(subtypes!));
		Assert.DoesNotContain("GetSupertypesAsync", mute.Calls);
		Assert.DoesNotContain("GetSubtypesAsync", mute.Calls);
	}

	[TestMethod]
	public async Task GetIncomingCallsAsync_AfterDisposal_AnswersNull()
	{
		HierarchyItem root = Item("root");

		StubFeatureProvider owner = Member().Answer<IReadOnlyList<HierarchyItem>>("PrepareCallHierarchyAsync", [root]);
		var composite = new CompositeLanguageServerFeatureProvider([owner]);

		await composite.PrepareCallHierarchyAsync(new HierarchyRequest(s_document, "abc", 0), TestContext.CancellationToken);
		composite.Dispose();

		Assert.IsNull(await composite.GetIncomingCallsAsync(root, TestContext.CancellationToken));
		Assert.DoesNotContain("GetIncomingCallsAsync", owner.Calls);
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_ReportsTheBatchesOfEveryMemberAndJoinsTheAnswersInMemberOrder()
	{
		WorkspaceSymbol alpha = Symbol("alpha");
		WorkspaceSymbol beta = Symbol("beta");
		WorkspaceSymbol gamma = Symbol("gamma");

		StubFeatureProvider first = Member()
			.Handle(
				"StreamWorkspaceSymbolsAsync",

				arguments =>
					Stream(
						arguments,

						batches:
						[
							[alpha],
						],

						result: [alpha, beta]
					)
			);

		StubFeatureProvider second = Member()
			.Handle(
				"StreamWorkspaceSymbolsAsync",

				arguments =>
					Stream(
						arguments,

						batches:
						[
							[gamma],
						],

						result: [gamma]
					)
			);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		var reported = new List<string>();
		var progress = new SynchronousProgress(batch => reported.AddRange(batch.Select(symbol => symbol.Name)));

		IReadOnlyList<WorkspaceSymbol> symbols = await composite.StreamWorkspaceSymbolsAsync(
			new WorkspaceSymbolRequest("a"),
			progress,
			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["alpha", "beta", "gamma"], symbols.Select(symbol => symbol.Name));
		Assert.AreSequenceEqual(["alpha", "gamma"], reported, Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_AnAvailableMemberWithoutTheFeature_IsNotAsked()
	{
		StubFeatureProvider lacking = Member(isAvailable: true);

		using var composite = new CompositeLanguageServerFeatureProvider([lacking]);

		IReadOnlyList<WorkspaceSymbol> symbols = await composite.StreamWorkspaceSymbolsAsync(
			new WorkspaceSymbolRequest("a"),
			new SynchronousProgress(_ => { }),
			TestContext.CancellationToken
		);

		Assert.IsEmpty(symbols);
		Assert.DoesNotContain("StreamWorkspaceSymbolsAsync", lacking.Calls);
	}

	[TestMethod]
	public async Task IsLoading_HoldsWhileAMemberLoads_AndTheWaitEndsWhenEveryMemberIsReady()
	{
		var release = new TaskCompletionSource();

		StubFeatureProvider ready = Member();
		StubFeatureProvider loading = Member().Handle("WaitUntilLoadedAsync", _ => release.Task);

		loading.IsLoading = true;

		using var composite = new CompositeLanguageServerFeatureProvider([ready, loading]);

		IWorkspaceSymbolReadiness readiness = composite;

		Assert.IsTrue(readiness.IsLoading);

		Task wait = readiness.WaitUntilLoadedAsync(TestContext.CancellationToken);

		Assert.IsFalse(wait.IsCompleted);

		release.SetResult();
		await wait;
		loading.IsLoading = false;

		Assert.IsFalse(readiness.IsLoading);
		Assert.Contains("WaitUntilLoadedAsync", ready.Calls);
	}

	[TestMethod]
	public async Task WaitUntilLoadedAsync_AMemberThatThrows_CountsAsLoaded()
	{
		StubFeatureProvider broken = Member().Fail("WaitUntilLoadedAsync", new InvalidOperationException("The member failed."));

		using var composite = new CompositeLanguageServerFeatureProvider([broken]);

		await ((IWorkspaceSymbolReadiness)composite).WaitUntilLoadedAsync(TestContext.CancellationToken);
	}

	[TestMethod]
	public void GetWorkspaceDiagnostics_JoinsTheListsOfTheMembersUnderEachDocumentInMemberOrder()
	{
		StubFeatureProvider first = Member()
			.Return("GetWorkspaceDiagnostics", Diagnostics((s_document, [WorkspaceWarning("first")]), (s_otherDocument, [WorkspaceWarning("only")])));

		StubFeatureProvider second = Member().Return("GetWorkspaceDiagnostics", Diagnostics((s_document, [WorkspaceWarning("second")])));

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> merged = composite.GetWorkspaceDiagnostics();

		Assert.AreSequenceEqual(["first", "second"], merged[s_document].Select(diagnostic => diagnostic.Message));
		Assert.AreEqual("only", Assert.ContainsSingle(merged[s_otherDocument]).Message);
	}

	[TestMethod]
	public void WorkspaceDiagnosticsChanged_CarriesTheListsOfEveryMemberThatServesTheDocument()
	{
		StubFeatureProvider raising = Member();
		StubFeatureProvider other = Member().Return("GetWorkspaceDiagnostics", Diagnostics((s_document, [WorkspaceWarning("other")])));

		using var composite = new CompositeLanguageServerFeatureProvider([other, raising]);

		var received = new List<WorkspaceDiagnosticsChangedEventArgs>();
		var senders = new List<object?>();

		composite.WorkspaceDiagnosticsChanged += (sender, eventArgs) =>
		{
			senders.Add(sender);
			received.Add(eventArgs);
		};

		raising.RaiseWorkspaceDiagnosticsChanged(raising, new WorkspaceDiagnosticsChangedEventArgs(s_document, [WorkspaceWarning("raised")]));

		WorkspaceDiagnosticsChangedEventArgs eventArgs = Assert.ContainsSingle(received);

		Assert.AreSame(composite, Assert.ContainsSingle(senders));
		Assert.AreSequenceEqual(["other", "raised"], eventArgs.Diagnostics.Select(diagnostic => diagnostic.Message));
	}

	[TestMethod]
	public void WorkspaceDiagnosticsChanged_FromAMemberThatDoesNotServeTheDocument_LeavesItsListOut()
	{
		StubFeatureProvider raising = Member();
		StubFeatureProvider serving = Member().Return("GetWorkspaceDiagnostics", Diagnostics((s_document, [WorkspaceWarning("serving")])));

		using var composite = new CompositeLanguageServerFeatureProvider(
			[raising, serving],
			new CompositeLanguageServerFeatureProviderOptions { Serves = (member, _) => !ReferenceEquals(member, raising) }
		);

		var received = new List<WorkspaceDiagnosticsChangedEventArgs>();

		composite.WorkspaceDiagnosticsChanged += (_, eventArgs) => received.Add(eventArgs);

		raising.RaiseWorkspaceDiagnosticsChanged(raising, new WorkspaceDiagnosticsChangedEventArgs(s_document, [WorkspaceWarning("raised")]));

		Assert.AreSequenceEqual(["serving"], Assert.ContainsSingle(received).Diagnostics.Select(diagnostic => diagnostic.Message));
	}

	[TestMethod]
	public void DiagnosticsChanged_FromAMemberThatDoesNotServeTheDocument_LeavesItsSetOut()
	{
		StubFeatureProvider raising = Member();

		StubFeatureProvider serving = Member()
			.Return("GetDiagnostics", new DiagnosticsSnapshot([new Diagnostic(DiagnosticSeverity.Warning, "serving", s_range)], 3));

		using var composite = new CompositeLanguageServerFeatureProvider(
			[raising, serving],
			new CompositeLanguageServerFeatureProviderOptions { Serves = (member, _) => !ReferenceEquals(member, raising) }
		);

		var received = new List<DiagnosticsChangedEventArgs>();

		composite.DiagnosticsChanged += (_, eventArgs) => received.Add(eventArgs);

		raising.RaiseDiagnosticsChanged(
			raising,
			new DiagnosticsChangedEventArgs(s_document, [new Diagnostic(DiagnosticSeverity.Error, "raised", s_range)], version: 9)
		);

		DiagnosticsChangedEventArgs eventArgs = Assert.ContainsSingle(received);

		Assert.AreSequenceEqual(["serving"], eventArgs.Diagnostics.Select(diagnostic => diagnostic.Message));
		Assert.AreEqual(3, eventArgs.Version);
	}

	[TestMethod]
	public void FeatureRefreshRequested_IsForwardedWithTheCompositeAsSender_UntilItIsDisposed()
	{
		StubFeatureProvider member = Member();

		var composite = new CompositeLanguageServerFeatureProvider([member]);

		var senders = new List<object?>();
		var kinds = new List<FeatureRefreshKinds>();

		composite.FeatureRefreshRequested += (sender, eventArgs) =>
		{
			senders.Add(sender);
			kinds.Add(eventArgs.Kind);
		};

		member.RaiseFeatureRefreshRequested(member, new FeatureRefreshRequestedEventArgs(FeatureRefreshKinds.CodeLenses));

		Assert.AreSame(composite, Assert.ContainsSingle(senders));
		Assert.AreEqual(FeatureRefreshKinds.CodeLenses, Assert.ContainsSingle(kinds));

		composite.Dispose();
		member.RaiseFeatureRefreshRequested(member, new FeatureRefreshRequestedEventArgs(FeatureRefreshKinds.InlayHints));

		Assert.HasCount(1, kinds);
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_AfterTheDocumentRenamed_ForgetsTheOwnerOfTheOldName()
	{
		StubFeatureProvider first = Member()
			.Answer<IReadOnlyList<DocumentColor>?>("GetDocumentColorsAsync", [new DocumentColor(s_range, default)])
			.Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", []);

		StubFeatureProvider second = Member().Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", [Presentation("second")]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		await composite.GetDocumentColorsAsync(new DocumentColorRequest(s_document, "abc"), TestContext.CancellationToken);
		composite.RenameDocument(s_document, s_otherDocument, "abc");

		IReadOnlyList<ColorPresentation> presentations = await composite.GetColorPresentationsAsync(
			new ColorPresentationRequest(documentUri: s_document, documentText: "abc", range: s_range, color: default),
			TestContext.CancellationToken
		);

		Assert.AreEqual("second", Assert.ContainsSingle(presentations).Label);
	}

	[TestMethod]
	public async Task GetDocumentColorsAsync_ACallThatFinishesAfterDisposal_StillAnswersItsColors()
	{
		var release = new TaskCompletionSource<IReadOnlyList<DocumentColor>?>();

		StubFeatureProvider member = Member().Handle("GetDocumentColorsAsync", _ => release.Task);

		var composite = new CompositeLanguageServerFeatureProvider([member]);

		Task<IReadOnlyList<DocumentColor>?> colors = composite.GetDocumentColorsAsync(
			new DocumentColorRequest(s_document, "abc"),
			TestContext.CancellationToken
		);

		composite.Dispose();
		release.SetResult([new DocumentColor(s_range, default)]);

		Assert.AreEqual(s_range, Assert.ContainsSingle((await colors)!).Range);

		IReadOnlyList<ColorPresentation> presentations = await composite.GetColorPresentationsAsync(
			new ColorPresentationRequest(documentUri: s_document, documentText: "abc", range: s_range, color: default),
			TestContext.CancellationToken
		);

		Assert.IsEmpty(presentations);
	}

	[TestMethod]
	public async Task WaitUntilLoadedAsync_ACanceledCaller_Throws()
	{
		StubFeatureProvider loading = Member()
			.Handle("WaitUntilLoadedAsync", arguments => Task.Delay(Timeout.Infinite, (CancellationToken)arguments[0]!));

		using var composite = new CompositeLanguageServerFeatureProvider([loading]);
		using var cancellation = new CancellationTokenSource();

		Task wait = ((IWorkspaceSymbolReadiness)composite).WaitUntilLoadedAsync(cancellation.Token);

		Assert.IsFalse(wait.IsCompleted);

		await cancellation.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(() => wait);
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_MembersThatReportAtTheSameTime_ReachTheCallerOneBatchAtATime()
	{
		const int Batches = 200;

		WorkspaceSymbol symbol = Symbol("sample");

		using var composite = new CompositeLanguageServerFeatureProvider([
			ReportingMember(symbol, Batches),
			ReportingMember(symbol, Batches),
			ReportingMember(symbol, Batches),
		]);

		int running = 0;
		int overlapped = 0;
		int received = 0;

		var progress = new SynchronousProgress(_ =>
		{
			if (Interlocked.Increment(ref running) > 1)
				Interlocked.Increment(ref overlapped);

			Thread.SpinWait(200);
			received++;
			Interlocked.Decrement(ref running);
		});

		await composite.StreamWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("s"), progress, TestContext.CancellationToken);

		Assert.AreEqual(0, overlapped);
		Assert.AreEqual(3 * Batches, received);
	}

	[TestMethod]
	public void EveryCapabilityFlag_IsRoutedHereOrNamedAsAFlagOfTheFirstClassFeatures()
	{
		string[] siblingFlags =
		[
			nameof(LanguageServerFeatureProviderCapabilities.SupportsInlayHints),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsInlineCompletions),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsCodeLenses),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsDocumentColors),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsLinkedEditing),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsInlineValues),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsCallHierarchy),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsTypeHierarchy),
		];

		string[] firstClassFlags =
		[
			nameof(LanguageServerFeatureProviderCapabilities.SupportsHover),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsDefinition),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsTypeDefinition),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsDeclaration),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsImplementation),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsSignatureHelp),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsReferences),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsDocumentHighlights),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsSelectionRanges),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsDocumentLinks),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsRename),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsPrepareRename),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsCompletion),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsCodeActions),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsDocumentSymbols),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsWorkspaceSymbols),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsFormatting),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsRangeFormatting),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsOnTypeFormatting),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsFoldingRanges),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsSemanticTokensFull),
			nameof(LanguageServerFeatureProviderCapabilities.SupportsSemanticTokensRange),
		];

		string[] declared =
		[
			.. typeof(LanguageServerFeatureProviderCapabilities)
				.GetProperties()
				.Where(property => property.PropertyType == typeof(bool))
				.Select(property => property.Name)
				.Order(StringComparer.Ordinal),
		];

		// A flag that is new fails here until the composite routes its feature and a test names it above.
		Assert.AreSequenceEqual([.. siblingFlags.Concat(firstClassFlags).Order(StringComparer.Ordinal)], declared);
	}

	[TestMethod]
	public async Task EveryCapabilityFlagOfTheSiblingFeatures_HasARoutedFeatureThatReachesTheMember()
	{
		var request = new HierarchyRequest(s_document, "abc", 0);

		StubFeatureProvider member = Member(
			isAvailable: true,

			new LanguageServerFeatureProviderCapabilities
			{
				SupportsInlayHints = true,
				SupportsInlineCompletions = true,
				SupportsCodeLenses = true,
				SupportsDocumentColors = true,
				SupportsLinkedEditing = true,
				SupportsInlineValues = true,
				SupportsCallHierarchy = true,
				SupportsTypeHierarchy = true,
			}
		);

		using var composite = new CompositeLanguageServerFeatureProvider([member]);

		LanguageServerFeatureProviderCapabilities capabilities = composite.Capabilities;

		Assert.IsTrue(capabilities.SupportsInlayHints && capabilities.SupportsInlineCompletions && capabilities.SupportsCodeLenses);
		Assert.IsTrue(capabilities.SupportsDocumentColors && capabilities.SupportsLinkedEditing && capabilities.SupportsInlineValues);
		Assert.IsTrue(capabilities.SupportsCallHierarchy && capabilities.SupportsTypeHierarchy);

		await composite.GetInlayHintsAsync(new InlayHintRequest(s_document, "abc", s_range), TestContext.CancellationToken);
		await composite.GetInlineCompletionsAsync(new InlineCompletionRequest(s_document, "abc", 3), TestContext.CancellationToken);
		await composite.GetCodeLensesAsync(new CodeLensRequest(s_document, "abc"), TestContext.CancellationToken);
		await composite.GetDocumentColorsAsync(new DocumentColorRequest(s_document, "abc"), TestContext.CancellationToken);
		await composite.GetLinkedEditingRangesAsync(new LinkedEditingRangeRequest(s_document, "abc", 0), TestContext.CancellationToken);

		await composite.GetInlineValuesAsync(
			new InlineValueRequest(documentUri: s_document, documentText: "abc", range: s_range, context: new InlineValueContext(1, s_range)),
			TestContext.CancellationToken
		);

		await composite.PrepareCallHierarchyAsync(request, TestContext.CancellationToken);
		await composite.PrepareTypeHierarchyAsync(request, TestContext.CancellationToken);

		string[] expected =
		[
			"GetInlayHintsAsync",
			"GetInlineCompletionsAsync",
			"GetCodeLensesAsync",
			"GetDocumentColorsAsync",
			"GetLinkedEditingRangesAsync",
			"GetInlineValuesAsync",
			"PrepareCallHierarchyAsync",
			"PrepareTypeHierarchyAsync",
		];

		Assert.AreSequenceEqual(expected, member.Calls);
	}

	private static StubFeatureProvider Member(bool isAvailable = false, LanguageServerFeatureProviderCapabilities? capabilities = null) =>
		new() { IsAvailable = isAvailable, Capabilities = capabilities ?? LanguageServerFeatureProviderCapabilities.None };

	private static StubFeatureProvider ReportingMember(WorkspaceSymbol symbol, int batches)
	{
		return Member()
			.Handle(
				"StreamWorkspaceSymbolsAsync",
				arguments => ReportOnAnotherThread((IProgress<IReadOnlyList<WorkspaceSymbol>>)arguments[1]!, symbol, batches)
			);
	}

	private static Task<IReadOnlyList<WorkspaceSymbol>> ReportOnAnotherThread(
		IProgress<IReadOnlyList<WorkspaceSymbol>> progress,
		WorkspaceSymbol symbol,
		int batches
	)
	{
		return Task.Run<IReadOnlyList<WorkspaceSymbol>>(() =>
		{
			for (int index = 0; index < batches; index++)
				progress.Report([symbol]);

			return [];
		});
	}

	private static ColorPresentation Presentation(string label) => new(label, new TextIncrementalEdit(s_range, label));

	private static HierarchyItem Item(string name, DocumentUri? documentUri = null)
	{
		return new(
			name,
			kind: DocumentSymbolKind.Generic,
			documentUri: documentUri ?? s_document,
			range: new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 3)),
			selectionRange: new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1))
		);
	}

	private static WorkspaceSymbol Symbol(string name) => new(name, DocumentSymbolKind.Generic, new WorkspaceSymbolLocation(s_document));

	private static WorkspaceDiagnostic WorkspaceWarning(string message) =>
		new(DiagnosticSeverity.Warning, message, new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)));

	private static IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> Diagnostics(
		params (DocumentUri Document, IReadOnlyList<WorkspaceDiagnostic> List)[] entries
	)
	{
		return entries.ToDictionary(entry => entry.Document, entry => entry.List);
	}

	private static Task<IReadOnlyList<WorkspaceSymbol>> Stream(
		object?[] arguments,
		IReadOnlyList<IReadOnlyList<WorkspaceSymbol>> batches,
		IReadOnlyList<WorkspaceSymbol> result
	)
	{
		var progress = (IProgress<IReadOnlyList<WorkspaceSymbol>>)arguments[1]!;

		foreach (IReadOnlyList<WorkspaceSymbol> batch in batches)
			progress.Report(batch);

		return Task.FromResult(result);
	}

	// Reports on the calling thread, where Progress<T> would post to the synchronization context.
	private sealed class SynchronousProgress(Action<IReadOnlyList<WorkspaceSymbol>> receive) : IProgress<IReadOnlyList<WorkspaceSymbol>>
	{
		public void Report(IReadOnlyList<WorkspaceSymbol> value) => receive(value);
	}
}
