using Nickelony.CodeKit.Markdown.Model;
using Nickelony.CodeKit.Markdown.Planning;

namespace Nickelony.CodeKit.Markdown.Tests;

/// <summary>
/// Pins the layout decisions that both Markdown emitters take from the render plan: which blocks render, the spacing,
/// the heading size, the list markers, the tight-list and table-cell spacing suppression, the table cell structure,
/// which links are keyboard stops, and whether inline code is text.
/// </summary>
[TestClass]
public sealed class MarkdownRenderPlannerTests
{
	private static readonly MarkdownRenderTheme s_theme = MarkdownRenderTheme.Default with
	{
		BodyFontSize = 10.0,
		BlockSpacing = 7.0,
		HeadingFontSizeScales = [2.0, 1.5],
	};

	[TestMethod]
	public void Plan_EmptyModel_ReturnsNoBlocks() => Assert.IsEmpty(Plan([]));

	[TestMethod]
	public void Plan_Paragraph_SpacesBelowByTheBlockSpacing()
	{
		MarkdownParagraphPlan plan = Single<MarkdownParagraphPlan>(new MarkdownParagraph([new MarkdownText("hello")]));

		Assert.AreEqual(new MarkdownThickness(Left: 0.0, Top: 0.0, Right: 0.0, Bottom: 7.0), plan.Margin);
		Assert.IsFalse(plan.SuppressVerticalSpacing);
		Assert.AreEqual(new MarkdownTextPlan("hello"), plan.Inlines.Single());
	}

	[TestMethod]
	public void Plan_Heading_SpacesAboveAndBelowAndIsBold()
	{
		MarkdownHeadingPlan plan = Single<MarkdownHeadingPlan>(new MarkdownHeading(Level: 1, Inlines: []));

		Assert.AreEqual(new MarkdownThickness(Left: 0.0, Top: 7.0, Right: 0.0, Bottom: 7.0), plan.Margin);
		Assert.IsTrue(plan.IsBold);
	}

	[TestMethod]
	public void Plan_Heading_ScalesTheBodySizeByTheLevelAndReusesTheLastScale()
	{
		Assert.AreEqual(20.0, Single<MarkdownHeadingPlan>(new MarkdownHeading(Level: 1, Inlines: [])).FontSize);
		Assert.AreEqual(15.0, Single<MarkdownHeadingPlan>(new MarkdownHeading(Level: 2, Inlines: [])).FontSize);
		Assert.AreEqual(15.0, Single<MarkdownHeadingPlan>(new MarkdownHeading(Level: 6, Inlines: [])).FontSize);
	}

	[TestMethod]
	public void Plan_Heading_ExtremeScale_IsCappedAtTheMaxFontSize()
	{
		MarkdownRenderTheme theme = s_theme with { HeadingFontSizeScales = [1e9] };

		var plan = (MarkdownHeadingPlan)Plan(theme, new MarkdownHeading(Level: 1, Inlines: [])).Single();

		Assert.AreEqual(MarkdownRenderTheme.MaxFontSize, plan.FontSize);
	}

	[TestMethod]
	public void Plan_BlockOfAnUnknownKind_IsLeftOut()
	{
		IReadOnlyList<MarkdownBlockPlan> plans = Plan(new UnknownBlock(), new MarkdownThematicBreak(), new UnknownBlock());
		Assert.IsInstanceOfType<MarkdownThematicBreakPlan>(plans.Single());
	}

	[TestMethod]
	public void Plan_InlineOfAnUnknownKind_IsLeftOut()
	{
		MarkdownParagraphPlan plan = Single<MarkdownParagraphPlan>(
			new MarkdownParagraph([new UnknownInline(), new MarkdownText("kept"), new UnknownInline()])
		);

		Assert.AreEqual(new MarkdownTextPlan("kept"), plan.Inlines.Single());
	}

	[TestMethod]
	public void Plan_CodeBlock_CarriesTheModelBlock()
	{
		var codeBlock = new MarkdownCodeBlock(Language: "csharp", Code: "var x = 1;");
		Assert.AreSame(codeBlock, Single<MarkdownCodeBlockPlan>(codeBlock).Block);
	}

	[TestMethod]
	public void Plan_CodeBlock_CarriesTheSurfaceMetrics()
	{
		MarkdownRenderTheme theme = s_theme with { MaxCodeWidth = 300.0 };
		var plan = (MarkdownCodeBlockPlan)Plan(theme, new MarkdownCodeBlock(Language: null, Code: "x")).Single();

		Assert.AreEqual(MarkdownThickness.Symmetric(horizontal: 0.0, vertical: 7.0), plan.Margin);

		Assert.AreEqual(
			MarkdownThickness.Symmetric(MarkdownLayout.CodeBlockHorizontalPadding, MarkdownLayout.CodeBlockVerticalPadding),
			plan.Padding
		);

		Assert.AreEqual(MarkdownThickness.Uniform(MarkdownRenderTheme.Default.CodeBlockBorderThickness), plan.BorderThickness);
		Assert.AreEqual(MarkdownRenderTheme.Default.CodeBlockCornerRadius, plan.CornerRadius);
		Assert.AreEqual(300.0, plan.MaxWidth);

		// The code wraps inside the surface without its padding and border on both sides.
		Assert.AreEqual(
			MarkdownLayout.GetInnerContentWidth(
				300.0,
				MarkdownLayout.CodeBlockHorizontalPadding,
				MarkdownRenderTheme.Default.CodeBlockBorderThickness
			),

			plan.WrapWidth
		);
	}

	[TestMethod]
	public void Plan_NullArgument_ThrowsArgumentNullException()
	{
		var model = new MarkdownDocumentModel([]);

		Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownRenderPlanner.Plan(null!, s_theme, MarkdownRenderOptions.Default));
		Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownRenderPlanner.Plan(model, null!, MarkdownRenderOptions.Default));
		Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownRenderPlanner.Plan(model, s_theme, null!));
	}

	[TestMethod]
	public void Plan_ThematicBreak_UsesTheLayoutThicknessAndSpacesAboveAndBelow()
	{
		MarkdownThematicBreakPlan plan = Single<MarkdownThematicBreakPlan>(new MarkdownThematicBreak());

		Assert.AreEqual(MarkdownLayout.ThematicBreakThickness, plan.Thickness);
		Assert.AreEqual(new MarkdownThickness(Left: 0.0, Top: 7.0, Right: 0.0, Bottom: 7.0), plan.Margin);
	}

	[TestMethod]
	public void Plan_Quote_CarriesTheBarAndPaddingAndKeepsTheSpacingOfItsBlocks()
	{
		MarkdownQuotePlan plan = Single<MarkdownQuotePlan>(new MarkdownQuote([new MarkdownParagraph([])]));

		Assert.AreEqual(new MarkdownThickness(Left: 0.0, Top: 0.0, Right: 0.0, Bottom: 7.0), plan.Margin);

		Assert.AreEqual(
			new MarkdownThickness(Left: MarkdownRenderTheme.Default.QuoteBarThickness, Top: 0.0, Right: 0.0, Bottom: 0.0),
			plan.BorderThickness
		);

		Assert.AreEqual(
			new MarkdownThickness(
				Left: MarkdownLayout.QuoteHorizontalPadding,
				Top: MarkdownLayout.QuoteVerticalPadding,
				Right: MarkdownLayout.QuoteHorizontalPadding,
				Bottom: MarkdownLayout.QuoteVerticalPadding
			),

			plan.Padding
		);

		Assert.IsFalse(plan.Blocks.Single().SuppressVerticalSpacing);
	}

	[TestMethod]
	public void Plan_List_IndentsByTheLayoutIndentAndSpacesBelow()
	{
		MarkdownListPlan plan = Single<MarkdownListPlan>(List(isOrdered: false, startNumber: 1, isLoose: false, itemCount: 1));

		Assert.AreEqual(new MarkdownThickness(Left: MarkdownRenderTheme.Default.ListIndent, Top: 0.0, Right: 0.0, Bottom: 7.0), plan.Margin);
		Assert.AreEqual(MarkdownLayout.ListMarkerGap, plan.MarkerGap);
	}

	[TestMethod]
	public void Plan_BulletedList_GivesEveryItemTheBulletMarker()
	{
		MarkdownListPlan plan = Single<MarkdownListPlan>(List(isOrdered: false, startNumber: 1, isLoose: false, itemCount: 2));

		Assert.IsFalse(plan.IsOrdered);
		Assert.AreSequenceEqual(["\u2022", "\u2022"], [.. plan.Items.Select(item => item.Marker)]);
	}

	[TestMethod]
	public void Plan_OrderedList_NumbersTheMarkersFromTheStartNumber()
	{
		MarkdownListPlan plan = Single<MarkdownListPlan>(List(isOrdered: true, startNumber: 9, isLoose: false, itemCount: 3));

		Assert.IsTrue(plan.IsOrdered);
		Assert.AreEqual(9, plan.StartNumber);

		Assert.AreSequenceEqual(["9.", "10.", "11."], [.. plan.Items.Select(item => item.Marker)]);
	}

	[TestMethod]
	public void Plan_TightList_SuppressesTheVerticalSpacingOfItsItemBlocks()
	{
		MarkdownListPlan plan = Single<MarkdownListPlan>(List(isOrdered: false, startNumber: 1, isLoose: false, itemCount: 2));

		Assert.IsTrue(plan.Items.SelectMany(item => item.Blocks).All(block => block.SuppressVerticalSpacing));
		Assert.IsFalse(plan.SuppressVerticalSpacing);
	}

	[TestMethod]
	public void Plan_LooseList_KeepsTheVerticalSpacingOfItsItemBlocks()
	{
		MarkdownListPlan plan = Single<MarkdownListPlan>(List(isOrdered: false, startNumber: 1, isLoose: true, itemCount: 2));
		Assert.DoesNotContain(block => block.SuppressVerticalSpacing, plan.Items.SelectMany(item => item.Blocks));
	}

	[TestMethod]
	public void Plan_TightList_SuppressesTheItemBlockButNotTheBlocksNestedInIt()
	{
		var quote = new MarkdownQuote([new MarkdownParagraph([])]);
		var item = new MarkdownListItem([quote]);

		MarkdownListPlan plan = Single<MarkdownListPlan>(new MarkdownList(IsOrdered: false, StartNumber: 1, IsLoose: false, Items: [item]));
		var quotePlan = (MarkdownQuotePlan)plan.Items.Single().Blocks.Single();

		Assert.IsTrue(quotePlan.SuppressVerticalSpacing);
		Assert.IsFalse(quotePlan.Blocks.Single().SuppressVerticalSpacing);
	}

	[TestMethod]
	public void Plan_ListItemBlockOfAnUnknownKind_IsLeftOut()
	{
		var item = new MarkdownListItem([new UnknownBlock(), new MarkdownThematicBreak()]);
		MarkdownListPlan plan = Single<MarkdownListPlan>(new MarkdownList(IsOrdered: false, StartNumber: 1, IsLoose: true, Items: [item]));

		Assert.IsInstanceOfType<MarkdownThematicBreakPlan>(plan.Items.Single().Blocks.Single());
	}

	[TestMethod]
	public void Plan_Table_CountsTheColumnsOfTheWidestRow()
	{
		MarkdownTable table = Table(alignments: [null], rows: [Row(isHeader: true, cellCount: 2), Row(isHeader: false, cellCount: 3)]);
		Assert.AreEqual(3, Single<MarkdownTablePlan>(table).ColumnCount);
	}

	[TestMethod]
	public void Plan_Table_CountsTheColumnsOfTheAlignmentListWhenItIsWider()
	{
		MarkdownTable table = Table(alignments: [null, null, null, null], rows: [Row(isHeader: true, cellCount: 2)]);
		Assert.AreEqual(4, Single<MarkdownTablePlan>(table).ColumnCount);
	}

	[TestMethod]
	public void Plan_Table_SpacesBelowAndKeepsTheRowAndCellStructure()
	{
		MarkdownTable table = Table(alignments: [null, null], rows: [Row(isHeader: true, cellCount: 2), Row(isHeader: false, cellCount: 2)]);

		MarkdownTablePlan plan = Single<MarkdownTablePlan>(table);

		Assert.AreEqual(new MarkdownThickness(Left: 0.0, Top: 0.0, Right: 0.0, Bottom: 7.0), plan.Margin);
		Assert.AreSequenceEqual([2, 2], [.. plan.Rows.Select(row => row.Cells.Count)]);
	}

	[TestMethod]
	public void Plan_TableCell_PadsAndBordersItselfAndSuppressesTheSpacingOfItsBlocks()
	{
		MarkdownTablePlan plan = Single<MarkdownTablePlan>(Table(alignments: [null], rows: [Row(isHeader: false, cellCount: 1)]));

		MarkdownTableCellPlan cell = plan.Rows.Single().Cells.Single();

		Assert.AreEqual(
			new MarkdownThickness(
				Left: MarkdownRenderTheme.Default.TableCellHorizontalPadding,
				Top: MarkdownRenderTheme.Default.TableCellVerticalPadding,
				Right: MarkdownRenderTheme.Default.TableCellHorizontalPadding,
				Bottom: MarkdownRenderTheme.Default.TableCellVerticalPadding
			),

			cell.Padding
		);

		Assert.AreEqual(MarkdownThickness.Uniform(MarkdownLayout.TableCellBorderThickness), cell.BorderThickness);
		Assert.IsTrue(cell.Blocks.Single().SuppressVerticalSpacing);
	}

	[TestMethod]
	public void Plan_TableCell_OnlyTheHeaderRowIsBold()
	{
		MarkdownTablePlan plan = Single<MarkdownTablePlan>(
			Table(alignments: [null], rows: [Row(isHeader: true, cellCount: 1), Row(isHeader: false, cellCount: 1)])
		);

		Assert.IsTrue(plan.Rows[0].Cells.Single().IsBold);
		Assert.IsFalse(plan.Rows[1].Cells.Single().IsBold);
	}

	[TestMethod]
	public void Plan_TableCell_CarriesTheAlignmentOfItsColumn()
	{
		MarkdownTableCell[] cells =
		[
			new MarkdownTableCell([], MarkdownColumnAlignment.Left),
			new MarkdownTableCell([], MarkdownColumnAlignment.Center),
			new MarkdownTableCell([], MarkdownColumnAlignment.Right),
			new MarkdownTableCell([], Alignment: null),
		];

		var table = new MarkdownTable([new MarkdownTableRow(IsHeader: false, cells)], []);

		MarkdownColumnAlignment?[] alignments = [.. Single<MarkdownTablePlan>(table).Rows.Single().Cells.Select(cell => cell.Alignment)];

		Assert.AreSequenceEqual([MarkdownColumnAlignment.Left, MarkdownColumnAlignment.Center, MarkdownColumnAlignment.Right, null], alignments);
	}

	[TestMethod]
	public void Plan_Link_OpenableTargetWithContentInteraction_IsFocusable()
	{
		var uri = new Uri("https://example.com/");

		MarkdownLinkPlan link = PlanLink(
			new MarkdownLink(uri, [new MarkdownText("docs")]),
			new MarkdownRenderOptions { AllowContentInteraction = true }
		);

		Assert.AreEqual(uri, link.OpenableUri);
		Assert.IsTrue(link.IsFocusable);
		Assert.AreEqual(new MarkdownTextPlan("docs"), link.Inlines.Single());
	}

	[TestMethod]
	public void Plan_Link_OpenableTargetWithoutContentInteraction_IsNotFocusable()
	{
		MarkdownLinkPlan link = PlanLink(new MarkdownLink(new Uri("https://example.com/"), []), MarkdownRenderOptions.Default);
		Assert.IsFalse(link.IsFocusable);
	}

	[TestMethod]
	public void Plan_Link_WithoutOpenableTarget_IsNeverFocusable()
	{
		MarkdownLinkPlan link = PlanLink(
			new MarkdownLink(OpenableUri: null, Inlines: []),
			new MarkdownRenderOptions { AllowContentInteraction = true }
		);

		Assert.IsNull(link.OpenableUri);
		Assert.IsFalse(link.IsFocusable);
	}

	[TestMethod]
	public void Plan_Link_ByDefault_IsUnderlinedAndShowsTheHandCursor()
	{
		MarkdownLinkPlan link = PlanLink(new MarkdownLink(new Uri("https://example.com/"), []), MarkdownRenderOptions.Default);

		Assert.IsTrue(link.IsUnderlined);
		Assert.IsTrue(link.UsesHandCursor);
	}

	[TestMethod]
	public void Plan_Link_WithTheAffordancesTurnedOff_CarriesThem()
	{
		MarkdownLinkPlan link = PlanLink(
			new MarkdownLink(new Uri("https://example.com/"), []),
			new MarkdownRenderOptions { UnderlineLinks = false, UseHandCursorOverLinks = false }
		);

		Assert.IsFalse(link.IsUnderlined);
		Assert.IsFalse(link.UsesHandCursor);
	}

	[TestMethod]
	public void Plan_Link_AllowLinkFocusOverridesContentInteraction_ForAnOpenableTargetOnly()
	{
		var focusable = new MarkdownRenderOptions { AllowLinkFocus = true };
		var notFocusable = new MarkdownRenderOptions { AllowContentInteraction = true, AllowLinkFocus = false };

		Assert.IsTrue(PlanLink(new MarkdownLink(new Uri("https://example.com/"), []), focusable).IsFocusable);
		Assert.IsFalse(PlanLink(new MarkdownLink(new Uri("https://example.com/"), []), notFocusable).IsFocusable);
		Assert.IsFalse(PlanLink(new MarkdownLink(OpenableUri: null, Inlines: []), focusable).IsFocusable);
	}

	[TestMethod]
	public void Plan_ThemeGeometry_ReachesTheQuoteTheListTheTableTheCodeBlockAndTheCodeSpan()
	{
		MarkdownRenderTheme theme = s_theme with
		{
			QuoteBarThickness = 5.0,
			ListIndent = 24.0,
			CodeBlockCornerRadius = 7.0,
			CodeBlockBorderThickness = 2.0,
			TableCellHorizontalPadding = 9.0,
			TableCellVerticalPadding = 3.0,
			InlineCodeHorizontalPadding = 6.0,
			InlineCodeVerticalPadding = 2.5,
		};

		Assert.AreEqual(5.0, ((MarkdownQuotePlan)Plan(theme, new MarkdownQuote([])).Single()).BorderThickness.Left);

		Assert.AreEqual(
			24.0,
			((MarkdownListPlan)Plan(theme, List(isOrdered: false, startNumber: 1, isLoose: false, itemCount: 1)).Single()).Margin.Left
		);

		var code = (MarkdownCodeBlockPlan)Plan(theme, new MarkdownCodeBlock("lua", "x")).Single();

		Assert.AreEqual(7.0, code.CornerRadius);
		Assert.AreEqual(MarkdownThickness.Uniform(2.0), code.BorderThickness);

		var span = (MarkdownCodeSpanPlan)
			((MarkdownParagraphPlan)Plan(theme, new MarkdownParagraph([new MarkdownCodeSpan("x")])).Single()).Inlines.Single();

		Assert.AreEqual(MarkdownThickness.Symmetric(6.0, 2.5), span.Padding);
	}

	[TestMethod]
	public void Plan_CodeSpan_SizesItsTextBySubtractingThePaddingAndBorderFromTheMaxCodeWidth()
	{
		MarkdownRenderTheme theme = s_theme with { MaxCodeWidth = 300.0 };

		var paragraph = (MarkdownParagraphPlan)Plan(theme, new MarkdownParagraph([new MarkdownCodeSpan("x")])).Single();
		var codeSpan = (MarkdownCodeSpanPlan)paragraph.Inlines.Single();

		Assert.AreEqual("x", codeSpan.Text);

		Assert.AreEqual(
			MarkdownLayout.GetInnerContentWidth(
				300.0,
				MarkdownRenderTheme.Default.InlineCodeHorizontalPadding,
				MarkdownLayout.InlineCodeBorderThickness
			),

			codeSpan.MaxWidth
		);

		Assert.AreEqual(MarkdownLayout.InlineCodeCornerRadius, codeSpan.CornerRadius);
		Assert.AreEqual(MarkdownThickness.Uniform(MarkdownLayout.InlineCodeBorderThickness), codeSpan.BorderThickness);

		Assert.AreEqual(
			MarkdownThickness.Symmetric(
				MarkdownRenderTheme.Default.InlineCodeHorizontalPadding,
				MarkdownRenderTheme.Default.InlineCodeVerticalPadding
			),

			codeSpan.Padding
		);
	}

	[TestMethod]
	public void Plan_CodeSpanWithContentInteraction_IsTextOfTheBlock()
	{
		var emphasis = new MarkdownEmphasis(MarkdownEmphasisKind.Bold, [new MarkdownCodeSpan("nested")]);

		IReadOnlyList<MarkdownBlockPlan> plans = MarkdownRenderPlanner.Plan(
			new MarkdownDocumentModel([new MarkdownParagraph([new MarkdownCodeSpan("x"), emphasis])]),
			s_theme,
			new MarkdownRenderOptions { AllowContentInteraction = true }
		);

		var paragraph = (MarkdownParagraphPlan)plans.Single();

		Assert.AreEqual(new MarkdownCodeTextPlan("x"), paragraph.Inlines[0]);
		Assert.AreEqual(new MarkdownCodeTextPlan("nested"), ((MarkdownEmphasisPlan)paragraph.Inlines[1]).Inlines.Single());
	}

	[TestMethod]
	public void Plan_CodeSpanWithoutContentInteraction_IsTheBorderedSurface()
	{
		var paragraph = (MarkdownParagraphPlan)Plan(new MarkdownParagraph([new MarkdownCodeSpan("x")])).Single();
		Assert.IsInstanceOfType<MarkdownCodeSpanPlan>(paragraph.Inlines.Single());
	}

	[TestMethod]
	public void Plan_InlineContainers_KeepTheirNestedContentInOrder()
	{
		var inlines = new MarkdownInline[]
		{
			new MarkdownEmphasis(MarkdownEmphasisKind.Bold, [new MarkdownText("b")]),
			new MarkdownLineBreak(),
			new MarkdownImagePlaceholder("img"),
			new MarkdownSpan([new MarkdownText("s"), new UnknownInline()]),
		};

		MarkdownParagraphPlan paragraph = Single<MarkdownParagraphPlan>(new MarkdownParagraph(inlines));

		var emphasis = (MarkdownEmphasisPlan)paragraph.Inlines[0];
		var span = (MarkdownSpanPlan)paragraph.Inlines[3];

		Assert.AreEqual(MarkdownEmphasisKind.Bold, emphasis.Kind);
		Assert.AreEqual(new MarkdownTextPlan("b"), emphasis.Inlines.Single());
		Assert.IsInstanceOfType<MarkdownLineBreakPlan>(paragraph.Inlines[1]);
		Assert.AreEqual(new MarkdownImagePlaceholderPlan("img"), paragraph.Inlines[2]);
		Assert.AreEqual(new MarkdownTextPlan("s"), span.Inlines.Single());
	}

	[TestMethod]
	public void Plan_ParsedMarkdown_PlansTheBlocksInSourceOrder()
	{
		MarkdownDocumentModel model = MarkdownDocumentModelBuilder.Build(
			"# Title\n\ntext\n\n1. one\n2. two\n\n---\n",
			MarkdownRenderOptions.Default.SupportedLinkSchemes
		);

		IReadOnlyList<MarkdownBlockPlan> plans = MarkdownRenderPlanner.Plan(model, s_theme, MarkdownRenderOptions.Default);

		Assert.IsInstanceOfType<MarkdownHeadingPlan>(plans[0]);
		Assert.IsInstanceOfType<MarkdownParagraphPlan>(plans[1]);
		Assert.IsInstanceOfType<MarkdownListPlan>(plans[2]);
		Assert.IsInstanceOfType<MarkdownThematicBreakPlan>(plans[3]);
		Assert.HasCount(4, plans);
	}

	[TestMethod]
	public void Plan_TaskCheckbox_IsAGlyphOfItsState()
	{
		var plan = (MarkdownParagraphPlan)Plan(new MarkdownParagraph([new MarkdownTaskCheckbox(false), new MarkdownTaskCheckbox(true)])).Single();

		Assert.AreEqual(new MarkdownTaskCheckboxPlan(IsChecked: false, Glyph: "\u2610"), plan.Inlines[0]);
		Assert.AreEqual(new MarkdownTaskCheckboxPlan(IsChecked: true, Glyph: "\u2611"), plan.Inlines[1]);
	}

	[TestMethod]
	public void Plan_FootnoteReference_IsWrittenInSuperscriptDigits()
	{
		var plan = (MarkdownParagraphPlan)
			Plan(new MarkdownParagraph([new MarkdownFootnoteReference(1), new MarkdownFootnoteReference(23), new MarkdownFootnoteReference(4056789)]))
				.Single();

		Assert.AreEqual(new MarkdownFootnoteReferencePlan(Number: 1, Text: "\u00B9"), plan.Inlines[0]);
		Assert.AreEqual(new MarkdownFootnoteReferencePlan(Number: 23, Text: "\u00B2\u00B3"), plan.Inlines[1]);
		Assert.AreEqual("\u2074\u2070\u2075\u2076\u2077\u2078\u2079", ((MarkdownFootnoteReferencePlan)plan.Inlines[2]).Text);
	}

	[TestMethod]
	public void Plan_BulletedListOfTasks_HasNoMarkers()
	{
		MarkdownListPlan plan = Single<MarkdownListPlan>(TaskList(isOrdered: false, taskItemCount: 2, plainItemCount: 0));

		Assert.IsFalse(plan.HasMarkers);
		Assert.AreSequenceEqual([string.Empty, string.Empty], [.. plan.Items.Select(item => item.Marker)]);
	}

	[TestMethod]
	public void Plan_BulletedListMixingTasksAndPlainItems_KeepsItsBullets()
	{
		MarkdownListPlan plan = Single<MarkdownListPlan>(TaskList(isOrdered: false, taskItemCount: 1, plainItemCount: 1));

		Assert.IsTrue(plan.HasMarkers);
		Assert.AreSequenceEqual(["\u2022", "\u2022"], [.. plan.Items.Select(item => item.Marker)]);
	}

	[TestMethod]
	public void Plan_OrderedListOfTasks_KeepsItsNumbers()
	{
		MarkdownListPlan plan = Single<MarkdownListPlan>(TaskList(isOrdered: true, taskItemCount: 2, plainItemCount: 0));

		Assert.IsTrue(plan.HasMarkers);
		Assert.AreSequenceEqual(["1.", "2."], [.. plan.Items.Select(item => item.Marker)]);
	}

	[TestMethod]
	public void Plan_ListOfPlainItems_HasMarkers() =>
		Assert.IsTrue(Single<MarkdownListPlan>(List(isOrdered: false, startNumber: 1, isLoose: false, itemCount: 2)).HasMarkers);

	[TestMethod]
	public void Plan_BlockWithSourceText_CarriesItToItsPlanInsideAContainer()
	{
		var quote = new MarkdownQuote([new MarkdownParagraph([]) { SourceText = "inner" }]) { SourceText = "> inner" };

		var plan = (MarkdownQuotePlan)Plan(quote).Single();

		Assert.AreEqual("> inner", plan.SourceText);
		Assert.AreEqual("inner", plan.Blocks.Single().SourceText);
	}

	[TestMethod]
	public void Plan_TightListItem_KeepsTheSourceTextBesideTheSuppressedSpacing()
	{
		var list = new MarkdownList(
			IsOrdered: false,
			StartNumber: 1,
			IsLoose: false,
			Items: [new MarkdownListItem([new MarkdownParagraph([]) { SourceText = "item" }])]
		);

		MarkdownBlockPlan item = Single<MarkdownListPlan>(list).Items.Single().Blocks.Single();

		Assert.IsTrue(item.SuppressVerticalSpacing);
		Assert.AreEqual("item", item.SourceText);
	}

	private static MarkdownList TaskList(bool isOrdered, int taskItemCount, int plainItemCount)
	{
		MarkdownListItem Task() => new([new MarkdownParagraph([new MarkdownTaskCheckbox(false), new MarkdownText(" task")])]);
		MarkdownListItem Plain() => new([new MarkdownParagraph([new MarkdownText("plain")])]);

		MarkdownListItem[] items =
		[
			.. Enumerable.Range(0, taskItemCount).Select(_ => Task()),
			.. Enumerable.Range(0, plainItemCount).Select(_ => Plain()),
		];

		return new MarkdownList(isOrdered, StartNumber: 1, IsLoose: false, items);
	}

	[TestMethod]
	public void GetRequiredWidth_ByDefault_IsZeroForATableWiderThanTheLimit()
	{
		MarkdownRenderTheme theme = s_theme with { MaxWidth = 300.0 };
		Assert.AreEqual(0.0, GetRequiredWidth(theme, MarkdownRenderOptions.Default, WideTable(columnCount: 20)));
	}

	[TestMethod]
	public void GetRequiredWidth_WhenScrolling_IsTheWidthOfTheColumnsOfATableWiderThanTheLimit()
	{
		MarkdownRenderTheme theme = s_theme with { MaxWidth = 300.0 };

		double width = GetRequiredWidth(theme, ScrollingOptions, WideTable(columnCount: 20));

		Assert.AreEqual(800.0, width, "Twenty columns of the minimum width.");
	}

	[TestMethod]
	public void GetRequiredWidth_WhenScrolling_IsZeroForATableThatFitsTheLimit()
	{
		MarkdownRenderTheme theme = s_theme with { MaxWidth = 300.0 };
		Assert.AreEqual(0.0, GetRequiredWidth(theme, ScrollingOptions, WideTable(columnCount: 7)));
	}

	[TestMethod]
	public void GetRequiredWidth_WhenScrolling_IsZeroForAnUnboundedLimit()
	{
		MarkdownRenderTheme theme = s_theme with { MaxWidth = double.PositiveInfinity };
		Assert.AreEqual(0.0, GetRequiredWidth(theme, ScrollingOptions, WideTable(columnCount: 200)));
	}

	[TestMethod]
	public void GetRequiredWidth_WhenScrolling_AddsTheRoomOfTheQuotesAndListsAroundTheTable()
	{
		MarkdownRenderTheme theme = s_theme with { MaxWidth = 300.0 };
		MarkdownTable table = WideTable(columnCount: 8);

		double bare = GetRequiredWidth(theme, ScrollingOptions, table);
		double inQuote = GetRequiredWidth(theme, ScrollingOptions, new MarkdownQuote([table]));

		double inList = GetRequiredWidth(
			theme,
			ScrollingOptions,
			new MarkdownList(IsOrdered: false, StartNumber: 1, IsLoose: false, Items: [new MarkdownListItem([table])])
		);

		Assert.AreEqual(320.0, bare);
		Assert.IsGreaterThan(bare, inQuote);
		Assert.IsGreaterThan(bare, inList);
	}

	[TestMethod]
	public void GetRequiredWidth_WhenScrolling_TakesTheWidestTable()
	{
		MarkdownRenderTheme theme = s_theme with { MaxWidth = 300.0 };

		Assert.AreEqual(
			1200.0,
			GetRequiredWidth(theme, ScrollingOptions, WideTable(columnCount: 9), WideTable(columnCount: 30), WideTable(columnCount: 12))
		);
	}

	[TestMethod]
	public void GetRequiredWidth_NullArguments_Throw()
	{
		IReadOnlyList<MarkdownBlockPlan> plans = Plan();

		Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownRenderPlanner.GetRequiredWidth(null!, s_theme, MarkdownRenderOptions.Default));
		Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownRenderPlanner.GetRequiredWidth(plans, null!, MarkdownRenderOptions.Default));
		Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownRenderPlanner.GetRequiredWidth(plans, s_theme, null!));
	}

	private static readonly MarkdownRenderOptions ScrollingOptions = new() { WideContent = MarkdownWideContentMode.ScrollHorizontally };

	private static double GetRequiredWidth(MarkdownRenderTheme theme, MarkdownRenderOptions options, params MarkdownBlock[] blocks) =>
		MarkdownRenderPlanner.GetRequiredWidth(MarkdownRenderPlanner.Plan(new MarkdownDocumentModel(blocks), theme, options), theme, options);

	private static MarkdownTable WideTable(int columnCount) =>
		Table(alignments: new MarkdownColumnAlignment?[columnCount], rows: [Row(isHeader: true, cellCount: columnCount)]);

	private static IReadOnlyList<MarkdownBlockPlan> Plan(params MarkdownBlock[] blocks) => Plan(s_theme, blocks);

	private static IReadOnlyList<MarkdownBlockPlan> Plan(MarkdownRenderTheme theme, params MarkdownBlock[] blocks) =>
		MarkdownRenderPlanner.Plan(new MarkdownDocumentModel(blocks), theme, MarkdownRenderOptions.Default);

	private static TPlan Single<TPlan>(MarkdownBlock block)
		where TPlan : MarkdownBlockPlan
	{
		return (TPlan)Plan(block).Single();
	}

	private static MarkdownLinkPlan PlanLink(MarkdownLink link, MarkdownRenderOptions options)
	{
		IReadOnlyList<MarkdownBlockPlan> plans = MarkdownRenderPlanner.Plan(
			new MarkdownDocumentModel([new MarkdownParagraph([link])]),
			s_theme,
			options
		);

		return (MarkdownLinkPlan)((MarkdownParagraphPlan)plans.Single()).Inlines.Single();
	}

	private static MarkdownList List(bool isOrdered, int startNumber, bool isLoose, int itemCount)
	{
		MarkdownListItem[] items = [.. Enumerable.Range(0, itemCount).Select(_ => new MarkdownListItem([new MarkdownParagraph([])]))];
		return new MarkdownList(isOrdered, startNumber, isLoose, items);
	}

	private static MarkdownTable Table(IReadOnlyList<MarkdownColumnAlignment?> alignments, IReadOnlyList<MarkdownTableRow> rows) =>
		new(rows, alignments);

	private static MarkdownTableRow Row(bool isHeader, int cellCount)
	{
		MarkdownTableCell[] cells =
		[
			.. Enumerable.Range(0, cellCount).Select(_ => new MarkdownTableCell([new MarkdownParagraph([])], Alignment: null)),
		];

		return new MarkdownTableRow(isHeader, cells);
	}

	private sealed record UnknownBlock : MarkdownBlock;

	private sealed record UnknownInline : MarkdownInline;
}
