using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how a composite provider routes an item back to the member that listed it, and the merges and document calls
/// that depend on that.
/// </summary>
[TestClass]
public sealed class CompositeLanguageServerFeatureProviderOwnershipTests
{
	private static readonly DocumentUri s_document = TestDocumentUris.Of(TestPaths.Script("a.test"));
	private static readonly DocumentUri s_target = TestDocumentUris.Of(TestPaths.Script("target.test"));

	private static readonly TextRange s_range = new(0, 3);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task ResolveAsync_OfALensTheSecondMemberListed_GoesToThatMember()
	{
		var lens = new CodeLens(s_range, "listed");
		var resolvedBySecond = new CodeLens(s_range, "second", command: null);

		StubFeatureProvider first = Member().Answer<IReadOnlyList<CodeLens>?>("GetCodeLensesAsync", []);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<CodeLens>?>("GetCodeLensesAsync", [lens])
			.Answer("ResolveAsyncCodeLens", resolvedBySecond);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		await composite.GetCodeLensesAsync(new CodeLensRequest(s_document, "abc"), TestContext.CancellationToken);

		CodeLens resolved = await ((ICodeLensResolver)composite).ResolveAsync(lens, TestContext.CancellationToken);

		Assert.AreSame(resolvedBySecond, resolved);
		Assert.DoesNotContain("ResolveAsyncCodeLens", first.Calls);
	}

	[TestMethod]
	public async Task ResolveAsync_OfAHintTheSecondMemberListed_GoesToThatMember()
	{
		var hint = new InlayHint(1, "a:");
		var resolvedBySecond = new InlayHint(1, "second:");

		StubFeatureProvider first = Member().Answer<IReadOnlyList<InlayHint>?>("GetInlayHintsAsync", []);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<InlayHint>?>("GetInlayHintsAsync", [hint])
			.Answer("ResolveAsyncInlayHint", resolvedBySecond);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		await composite.GetInlayHintsAsync(new InlayHintRequest(s_document, "abc", s_range), TestContext.CancellationToken);

		InlayHint resolved = await ((IInlayHintResolver)composite).ResolveAsync(hint, TestContext.CancellationToken);

		Assert.AreSame(resolvedBySecond, resolved);
		Assert.DoesNotContain("ResolveAsyncInlayHint", first.Calls);
	}

	[TestMethod]
	public async Task ResolveAsync_OfALinkTheSecondMemberListed_GoesToThatMember()
	{
		var link = new DocumentLink(s_range);
		var resolvedBySecond = new DocumentLink(s_range, s_target);

		StubFeatureProvider first = Member().Answer<IReadOnlyList<DocumentLink>?>("GetDocumentLinksAsync", []);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<DocumentLink>?>("GetDocumentLinksAsync", [link])
			.Answer("ResolveAsyncDocumentLink", resolvedBySecond);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		await composite.GetDocumentLinksAsync(new DocumentLinkRequest(s_document, "abc"), TestContext.CancellationToken);

		DocumentLink resolved = await ((IDocumentLinkResolver)composite).ResolveAsync(link, TestContext.CancellationToken);

		Assert.AreSame(resolvedBySecond, resolved);
		Assert.DoesNotContain("ResolveAsyncDocumentLink", first.Calls);
	}

	[TestMethod]
	public async Task ResolveAsync_OfASymbolTheSecondMemberListed_GoesToThatMember()
	{
		WorkspaceSymbol symbol = Symbol("listed");
		WorkspaceSymbol resolvedBySecond = Symbol("second");

		StubFeatureProvider first = Member().Answer<IReadOnlyList<WorkspaceSymbol>>("GetWorkspaceSymbolsAsync", []);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<WorkspaceSymbol>>("GetWorkspaceSymbolsAsync", [symbol])
			.Answer("ResolveAsyncWorkspaceSymbol", resolvedBySecond);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		await composite.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("l"), TestContext.CancellationToken);

		WorkspaceSymbol resolved = await ((IWorkspaceSymbolResolver)composite).ResolveAsync(symbol, TestContext.CancellationToken);

		Assert.AreSame(resolvedBySecond, resolved);
		Assert.DoesNotContain("ResolveAsyncWorkspaceSymbol", first.Calls);
	}

	[TestMethod]
	public async Task ResolveAsync_OfASymbolABatchReachedTheHostWithBeforeTheMemberAnswered_GoesToThatMember()
	{
		WorkspaceSymbol symbol = Symbol("streamed");
		WorkspaceSymbol resolvedBySecond = Symbol("second");

		StubFeatureProvider first = Member().Answer<IReadOnlyList<WorkspaceSymbol>>("StreamWorkspaceSymbolsAsync", []);

		StubFeatureProvider second = Member()
			.Handle(
				"StreamWorkspaceSymbolsAsync",

				arguments =>
				{
					((IProgress<IReadOnlyList<WorkspaceSymbol>>)arguments[1]!).Report([symbol]);
					return Task.FromResult<IReadOnlyList<WorkspaceSymbol>>([symbol]);
				}
			)
			.Answer("ResolveAsyncWorkspaceSymbol", resolvedBySecond);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		await composite.StreamWorkspaceSymbolsAsync(
			new WorkspaceSymbolRequest("s"),
			new Progress<IReadOnlyList<WorkspaceSymbol>>(),
			TestContext.CancellationToken
		);

		WorkspaceSymbol resolved = await ((IWorkspaceSymbolResolver)composite).ResolveAsync(symbol, TestContext.CancellationToken);

		Assert.AreSame(resolvedBySecond, resolved);
		Assert.DoesNotContain("ResolveAsyncWorkspaceSymbol", first.Calls);
	}

	[TestMethod]
	public async Task ResolveAsync_OfAnItemNoMemberListed_GoesToTheMembersInOrderUntilOneResolvesIt()
	{
		var lens = new CodeLens(s_range, "unlisted");
		var resolvedBySecond = new CodeLens(s_range, "second", command: null);

		StubFeatureProvider first = Member();
		StubFeatureProvider second = Member().Answer("ResolveAsyncCodeLens", resolvedBySecond);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		CodeLens resolved = await ((ICodeLensResolver)composite).ResolveAsync(lens, TestContext.CancellationToken);

		Assert.AreSame(resolvedBySecond, resolved);
		Assert.Contains("ResolveAsyncCodeLens", first.Calls);
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_AfterTheDocumentClosedDuringTheColorRequest_AsksTheMembersInOrder()
	{
		var release = new TaskCompletionSource<IReadOnlyList<DocumentColor>?>(TaskCreationOptions.RunContinuationsAsynchronously);

		StubFeatureProvider first = Member().Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", [Presentation("first")]);

		StubFeatureProvider second = Member()
			.Handle("GetDocumentColorsAsync", _ => release.Task)
			.Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", [Presentation("second")]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		var colorRequest = new DocumentColorRequest(s_document, "abc");
		var presentationRequest = new ColorPresentationRequest(documentUri: s_document, documentText: "abc", range: s_range, color: default);

		Task<IReadOnlyList<DocumentColor>?> asking = composite.GetDocumentColorsAsync(colorRequest, TestContext.CancellationToken);

		composite.CloseDocument(s_document);
		release.SetResult([new DocumentColor(s_range, default)]);

		Assert.IsNotNull(await asking);

		// The document closed before the colors arrived, so the composite remembered no owner and asks the members in order.
		IReadOnlyList<ColorPresentation> presentations = await composite.GetColorPresentationsAsync(
			presentationRequest,
			TestContext.CancellationToken
		);

		Assert.AreEqual("first", Assert.ContainsSingle(presentations).Label);
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_AfterAColorRequestThatFinishedOnAnOpenDocument_AsksTheMemberThatListedTheColor()
	{
		StubFeatureProvider first = Member().Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", [Presentation("first")]);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<DocumentColor>?>("GetDocumentColorsAsync", [new DocumentColor(s_range, default)])
			.Answer<IReadOnlyList<ColorPresentation>>("GetColorPresentationsAsync", [Presentation("second")]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		await composite.GetDocumentColorsAsync(new DocumentColorRequest(s_document, "abc"), TestContext.CancellationToken);

		IReadOnlyList<ColorPresentation> presentations = await composite.GetColorPresentationsAsync(
			new ColorPresentationRequest(documentUri: s_document, documentText: "abc", range: s_range, color: default),
			TestContext.CancellationToken
		);

		Assert.AreEqual("second", Assert.ContainsSingle(presentations).Label);
	}

	[TestMethod]
	public async Task GetDocumentLinksAsync_TwoMembersAnsweringTheSameRangeAndTarget_ListsTheLinkOnce()
	{
		StubFeatureProvider first = Member().Answer<IReadOnlyList<DocumentLink>?>("GetDocumentLinksAsync", [new DocumentLink(s_range, s_target)]);
		StubFeatureProvider second = Member().Answer<IReadOnlyList<DocumentLink>?>("GetDocumentLinksAsync", [new DocumentLink(s_range, s_target)]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		IReadOnlyList<DocumentLink>? links = await composite.GetDocumentLinksAsync(
			new DocumentLinkRequest(s_document, "abc"),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(links);
		Assert.HasCount(1, links);
	}

	[TestMethod]
	public async Task GetDocumentLinksAsync_TwoMembersAnsweringTheSameRangeWithoutATarget_KeepsBothLinks()
	{
		StubFeatureProvider first = Member().Answer<IReadOnlyList<DocumentLink>?>("GetDocumentLinksAsync", [new DocumentLink(s_range)]);
		StubFeatureProvider second = Member().Answer<IReadOnlyList<DocumentLink>?>("GetDocumentLinksAsync", [new DocumentLink(s_range)]);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		IReadOnlyList<DocumentLink>? links = await composite.GetDocumentLinksAsync(
			new DocumentLinkRequest(s_document, "abc"),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(links);
		Assert.HasCount(2, links);
	}

	[TestMethod]
	public async Task GetInlineCompletionsAsync_TwoMembersAnsweringTheSameSuggestion_ListsItOnce()
	{
		StubFeatureProvider first = Member()
			.Answer<IReadOnlyList<InlineCompletionItem>?>("GetInlineCompletionsAsync", [new InlineCompletionItem("print()")]);

		StubFeatureProvider second = Member()
			.Answer<IReadOnlyList<InlineCompletionItem>?>(
				"GetInlineCompletionsAsync",
				[new InlineCompletionItem("print()"), new InlineCompletionItem("print()", s_range)]
			);

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		IReadOnlyList<InlineCompletionItem>? items = await composite.GetInlineCompletionsAsync(
			new InlineCompletionRequest(s_document, "abc", 3),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(items);
		Assert.HasCount(2, items);
		Assert.IsNull(items[0].Range);
		Assert.AreEqual(s_range, items[1].Range);
	}

	[TestMethod]
	public async Task GetHoverAsync_APlainTextHoverBesideAMarkdownOne_IsEscapedInTheMarkdown()
	{
		StubFeatureProvider markdown = Member()
			.Answer<HoverInformation?>("GetHoverAsync", new HoverInformation(new MarkupContent("`int`", MarkupKind.Markdown)));

		StubFeatureProvider plain = Member()
			.Answer<HoverInformation?>(
				"GetHoverAsync",
				new HoverInformation(new MarkupContent("snake_case_name * 2 <T> # not a heading\nsecond line", MarkupKind.PlainText))
			);

		using var composite = new CompositeLanguageServerFeatureProvider([markdown, plain]);

		HoverInformation? hover = await composite.GetHoverAsync(new HoverRequest(s_document, "int x", 1), TestContext.CancellationToken);

		Assert.IsNotNull(hover);
		Assert.AreEqual(MarkupKind.Markdown, hover.Content.Kind);
		Assert.AreEqual("`int`\n\n---\n\nsnake\\_case\\_name \\* 2 \\<T\\> \\# not a heading  \nsecond line", hover.Content.Value);
	}

	[TestMethod]
	public async Task GetHoverAsync_APlainTextHoverWithListMarkers_ShowsThemAsWritten()
	{
		StubFeatureProvider markdown = Member()
			.Answer<HoverInformation?>("GetHoverAsync", new HoverInformation(new MarkupContent("`int`", MarkupKind.Markdown)));

		StubFeatureProvider plain = Member()
			.Answer<HoverInformation?>(
				"GetHoverAsync",
				new HoverInformation(new MarkupContent("- one\n2. two\n3.5 is not a marker\n-5 stays", MarkupKind.PlainText))
			);

		using var composite = new CompositeLanguageServerFeatureProvider([markdown, plain]);

		HoverInformation? hover = await composite.GetHoverAsync(new HoverRequest(s_document, "int x", 1), TestContext.CancellationToken);

		Assert.IsNotNull(hover);
		Assert.EndsWith("\\- one  \n2\\. two  \n3.5 is not a marker  \n-5 stays", hover.Content.Value);
	}

	[TestMethod]
	[DataRow("title\n---", "title  \n\\---", DisplayName = "a line of dashes under a line of text")]
	[DataRow("title\n===", "title  \n\\===", DisplayName = "a line of equal signs under a line of text")]
	[DataRow("title\n  ---", "title  \n  \\---", DisplayName = "an indented line of dashes")]
	[DataRow("title\n-", "title  \n\\-", DisplayName = "a single dash")]
	[DataRow("a---b\n-=-\n--5", "a---b  \n-=-  \n--5", DisplayName = "dashes inside text and mixed characters stay")]
	[DataRow("first\n    indented", "first  \n\u00A0\u00A0\u00A0\u00A0indented", DisplayName = "an indent of four spaces")]
	[DataRow("first\n\n    code", "first  \n  \n\u00A0\u00A0\u00A0\u00A0code", DisplayName = "an indent of four spaces after a blank line")]
	[DataRow("first\n\tindented", "first  \n\u00A0\u00A0\u00A0\u00A0indented", DisplayName = "an indent of a tab")]
	[DataRow("first\n   indented", "first  \n   indented", DisplayName = "an indent of three spaces stays")]
	[DataRow("first\n      \nsecond", "first  \n        \nsecond", DisplayName = "a line of white space stays blank")]
	public async Task GetHoverAsync_APlainTextHoverThatMarkdownWouldReadAsStructure_ShowsItAsWritten(string plainText, string expectedEnd)
	{
		StubFeatureProvider markdown = Member()
			.Answer<HoverInformation?>("GetHoverAsync", new HoverInformation(new MarkupContent("`int`", MarkupKind.Markdown)));

		StubFeatureProvider plain = Member()
			.Answer<HoverInformation?>("GetHoverAsync", new HoverInformation(new MarkupContent(plainText, MarkupKind.PlainText)));

		using var composite = new CompositeLanguageServerFeatureProvider([markdown, plain]);

		HoverInformation? hover = await composite.GetHoverAsync(new HoverRequest(s_document, "int x", 1), TestContext.CancellationToken);

		Assert.IsNotNull(hover);
		Assert.EndsWith("\n\n---\n\n" + expectedEnd, hover.Content.Value);
	}

	[TestMethod]
	public async Task GetHoverAsync_PlainTextHoversOnly_StaysUnescapedPlainText()
	{
		StubFeatureProvider first = Member()
			.Answer<HoverInformation?>("GetHoverAsync", new HoverInformation(new MarkupContent("a_b", MarkupKind.PlainText)));

		StubFeatureProvider second = Member()
			.Answer<HoverInformation?>("GetHoverAsync", new HoverInformation(new MarkupContent("c*d", MarkupKind.PlainText)));

		using var composite = new CompositeLanguageServerFeatureProvider([first, second]);

		HoverInformation? hover = await composite.GetHoverAsync(new HoverRequest(s_document, "x", 1), TestContext.CancellationToken);

		Assert.IsNotNull(hover);
		Assert.AreEqual(MarkupKind.PlainText, hover.Content.Kind);
		Assert.AreEqual("a_b\n\nc*d", hover.Content.Value);
	}

	[TestMethod]
	[DataRow("OpenDocument")]
	[DataRow("UpdateDocument")]
	[DataRow("CloseDocument")]
	[DataRow("MarkDocumentSaved")]
	[DataRow("RenameDocument")]
	public void DocumentCalls_AMemberThatThrows_DoesNotStopTheLaterMembers(string call)
	{
		StubFeatureProvider broken = Member().Fail(call, new InvalidOperationException("The member failed."));
		StubFeatureProvider healthy = Member();

		using var composite = new CompositeLanguageServerFeatureProvider([broken, healthy]);

		switch (call)
		{
			case "OpenDocument":
				composite.OpenDocument(s_document, "abc");
				break;

			case "UpdateDocument":
				composite.UpdateDocument(s_document, "abc");
				break;

			case "CloseDocument":
				composite.CloseDocument(s_document);
				break;

			case "MarkDocumentSaved":
				composite.MarkDocumentSaved(s_document);
				break;

			default:
				composite.RenameDocument(s_document, TestDocumentUris.Of(TestPaths.Script("b.test")), "abc");
				break;
		}

		Assert.Contains(call, healthy.Calls);
	}

	private static ColorPresentation Presentation(string label) => new(label, new TextIncrementalEdit(s_range, label));

	private static WorkspaceSymbol Symbol(string name) => new(name, DocumentSymbolKind.Generic, new WorkspaceSymbolLocation(s_document));

	private static StubFeatureProvider Member() => new() { IsAvailable = false, Capabilities = LanguageServerFeatureProviderCapabilities.None };
}
