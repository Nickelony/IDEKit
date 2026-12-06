using System.Globalization;
using System.Text;
using Nickelony.CodeKit.Markdown.Model;

namespace Nickelony.CodeKit.Markdown.Planning;

/// <summary>
/// Turns the Markdown content model into the render plan that an emitter creates toolkit elements from.
/// </summary>
/// <remarks>
/// The planner walks the model once and makes every decision that does not depend on a toolkit:
/// which blocks and inlines render, their spacing and heading size, and the list markers (none for a bulleted
/// list of tasks) and indent. It also decides which blocks of a tight list or a table cell lose their vertical spacing,
/// the table cell structure, which links are activatable and keyboard stops, and whether inline code is text or an embedded surface.
/// It never touches a toolkit type, so an emitter resolves brushes and fonts from the theme and decides
/// only how its elements are created.
/// </remarks>
public static class MarkdownRenderPlanner
{
	private const string BulletMarker = "\u2022";
	private const string UncheckedGlyph = "\u2610";
	private const string CheckedGlyph = "\u2611";

	// The superscript digits of Unicode are not contiguous (one, two and three sit in Latin-1), so the digit is looked up.
	private static readonly string[] s_superscriptDigits =
	[
		"\u2070",
		"\u00b9",
		"\u00b2",
		"\u00b3",
		"\u2074",
		"\u2075",
		"\u2076",
		"\u2077",
		"\u2078",
		"\u2079",
	];

	/// <summary>Plans the top-level blocks of a document.</summary>
	/// <param name="model">The document model to plan.</param>
	/// <param name="theme">The theme that supplies the block spacing and the heading scales.</param>
	/// <param name="options">
	/// The rendering options that decide which links are activatable and keyboard stops, what an image without alt text
	/// shows, and whether inline code is selectable text.
	/// </param>
	/// <returns>
	/// The plans of the blocks that render, in source order; a block of a kind the planner does not know is left out.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="model"/>, <paramref name="theme"/> or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	public static IReadOnlyList<MarkdownBlockPlan> Plan(MarkdownDocumentModel model, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		ArgumentNullException.ThrowIfNull(model);
		ArgumentNullException.ThrowIfNull(theme);
		ArgumentNullException.ThrowIfNull(options);

		return PlanBlocks(blocks: model.Blocks, theme, options, suppressVerticalSpacing: false);
	}

	/// <summary>
	/// Returns the width a document needs when its widest table does not fit the width limit of the theme.
	/// </summary>
	/// <param name="plans">The plans of the top-level blocks, as <see cref="Plan"/> returned them.</param>
	/// <param name="theme">The theme whose <see cref="MarkdownRenderTheme.MaxWidth"/> is the limit.</param>
	/// <param name="options">
	/// The rendering options whose <see cref="MarkdownRenderOptions.WideContent"/> selects the strategy.
	/// </param>
	/// <returns>
	/// The width the widest table needs, including the margins of the quotes
	/// and lists around it, when that exceeds the limit and <see cref="MarkdownRenderOptions.WideContent"/>
	/// is <see cref="MarkdownWideContentMode.ScrollHorizontally"/>; otherwise, <c>0</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="plans"/>, <paramref name="theme"/> or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A table needs a fixed width for each column, so the width grows with its column count and the theme
	/// limit never applies to it. The text is not measured, so a cell that holds a token that cannot wrap,
	/// such as a long URL, adds nothing. An unbounded limit has nothing to exceed, so the result is then <c>0</c>.
	/// An emitter gives the content this width, and the viewer scrolls to the part that the host leaves out.
	/// </remarks>
	public static double GetRequiredWidth(IReadOnlyList<MarkdownBlockPlan> plans, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		ArgumentNullException.ThrowIfNull(plans);
		ArgumentNullException.ThrowIfNull(theme);
		ArgumentNullException.ThrowIfNull(options);

		if (options.WideContent != MarkdownWideContentMode.ScrollHorizontally || double.IsInfinity(theme.MaxWidth))
			return 0.0;

		double widest = GetWidestTableWidth(plans, leadingWidth: 0.0);

		return widest > theme.MaxWidth ? widest : 0.0;
	}

	// The width a table needs plus the horizontal room that the quotes and lists around it take.
	private static double GetWidestTableWidth(IReadOnlyList<MarkdownBlockPlan> plans, double leadingWidth)
	{
		double widest = 0.0;

		foreach (MarkdownBlockPlan plan in plans)
		{
			double needed = plan switch
			{
				MarkdownTablePlan table => leadingWidth
					+ table.Margin.Left
					+ table.Margin.Right
					+ (table.ColumnCount * MarkdownLayout.MinTableColumnWidth),

				MarkdownQuotePlan quote => GetWidestTableWidth(
					quote.Blocks,

					leadingWidth
						+ quote.Margin.Left
						+ quote.Margin.Right
						+ quote.Padding.Left
						+ quote.Padding.Right
						+ quote.BorderThickness.Left
						+ quote.BorderThickness.Right
				),

				MarkdownListPlan list => list
					.Items.Select(item => GetWidestTableWidth(item.Blocks, leadingWidth + list.Margin.Left + list.Margin.Right + list.MarkerGap))
					.DefaultIfEmpty(0.0)
					.Max(),

				_ => 0.0,
			};

			widest = Math.Max(widest, needed);
		}

		return widest;
	}

	private static List<MarkdownBlockPlan> PlanBlocks(
		IReadOnlyList<MarkdownBlock> blocks,
		MarkdownRenderTheme theme,
		MarkdownRenderOptions options,
		bool suppressVerticalSpacing
	)
	{
		List<MarkdownBlockPlan> plans = [];

		foreach (MarkdownBlock block in blocks)
		{
			MarkdownBlockPlan? plan = PlanBlock(block, theme, options);

			if (plan is not null)
				plans.Add(plan with { SourceText = block.SourceText, SuppressVerticalSpacing = suppressVerticalSpacing });
		}

		return plans;
	}

	private static MarkdownBlockPlan? PlanBlock(MarkdownBlock block, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		return block switch
		{
			MarkdownParagraph paragraph => new MarkdownParagraphPlan(
				Margin: MarkdownThickness.Below(theme.BlockSpacing),
				Inlines: PlanInlines(paragraph.Inlines, theme, options)
			),

			MarkdownHeading heading => new MarkdownHeadingPlan(
				Margin: MarkdownThickness.Symmetric(horizontal: 0.0, vertical: theme.BlockSpacing),
				FontSize: GetHeadingFontSize(theme, heading.Level),
				IsBold: true,
				Inlines: PlanInlines(heading.Inlines, theme, options)
			),

			MarkdownCodeBlock codeBlock => PlanCodeBlock(codeBlock, theme),
			MarkdownQuote quote => PlanQuote(quote, theme, options),
			MarkdownList list => PlanList(list, theme, options),

			MarkdownThematicBreak => new MarkdownThematicBreakPlan(
				Margin: MarkdownThickness.Symmetric(horizontal: 0.0, vertical: theme.BlockSpacing),
				Thickness: MarkdownLayout.ThematicBreakThickness
			),

			MarkdownTable table => PlanTable(table, theme, options),
			_ => null,
		};
	}

	// The toolkit rejects a font size above its own limit, so an extreme scale would fail the whole rendering;
	// capping at the theme's maximum font size keeps the document renderable instead.
	private static double GetHeadingFontSize(MarkdownRenderTheme theme, int level)
	{
		return MarkdownLayout.GetHeadingFontSize(
			bodyFontSize: theme.BodyFontSize,
			scales: theme.HeadingFontSizeScales,
			level,
			maxFontSize: MarkdownRenderTheme.MaxFontSize
		);
	}

	private static MarkdownCodeBlockPlan PlanCodeBlock(MarkdownCodeBlock codeBlock, MarkdownRenderTheme theme)
	{
		return new MarkdownCodeBlockPlan(
			Block: codeBlock,
			Margin: MarkdownThickness.Symmetric(horizontal: 0.0, vertical: theme.BlockSpacing),
			Padding: MarkdownThickness.Symmetric(MarkdownLayout.CodeBlockHorizontalPadding, MarkdownLayout.CodeBlockVerticalPadding),
			BorderThickness: MarkdownThickness.Uniform(theme.CodeBlockBorderThickness),
			CornerRadius: theme.CodeBlockCornerRadius,
			MaxWidth: theme.MaxCodeWidth,

			// The editor stretches inside the border, so the width the code wraps at is the border's own content width.
			WrapWidth: MarkdownLayout.GetInnerContentWidth(
				theme.MaxCodeWidth,
				MarkdownLayout.CodeBlockHorizontalPadding,
				theme.CodeBlockBorderThickness
			)
		);
	}

	private static MarkdownQuotePlan PlanQuote(MarkdownQuote quote, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		return new MarkdownQuotePlan(
			Margin: MarkdownThickness.Below(theme.BlockSpacing),
			Padding: MarkdownThickness.Symmetric(MarkdownLayout.QuoteHorizontalPadding, MarkdownLayout.QuoteVerticalPadding),
			BorderThickness: new MarkdownThickness(Left: theme.QuoteBarThickness, Top: 0.0, Right: 0.0, Bottom: 0.0),
			Blocks: PlanBlocks(blocks: quote.Blocks, theme, options, suppressVerticalSpacing: false)
		);
	}

	private static MarkdownListPlan PlanList(MarkdownList list, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		List<MarkdownListItemPlan> items = new(list.Items.Count);

		// A checkbox stands where the bullet would, so a bulleted list of tasks shows no bullet; an ordered list keeps its numbers.
		bool hasMarkers = list.IsOrdered || !list.Items.All(IsTaskItem);

		for (int index = 0; index < list.Items.Count; index++)
		{
			MarkdownListItem item = list.Items[index];

			string marker =
				!hasMarkers ? string.Empty
				: list.IsOrdered ? (list.StartNumber + index).ToString(CultureInfo.InvariantCulture) + "."
				: BulletMarker;

			// A tight list suppresses the spacing that separates its items; a loose list keeps it.
			items.Add(new MarkdownListItemPlan(marker, PlanBlocks(blocks: item.Blocks, theme, options, suppressVerticalSpacing: !list.IsLoose)));
		}

		return new MarkdownListPlan(
			Margin: new MarkdownThickness(Left: theme.ListIndent, Top: 0.0, Right: 0.0, Bottom: theme.BlockSpacing),
			IsOrdered: list.IsOrdered,
			StartNumber: list.StartNumber,
			hasMarkers,
			MarkerGap: MarkdownLayout.ListMarkerGap,
			items
		);
	}

	private static bool IsTaskItem(MarkdownListItem item)
	{
		return item.Blocks.Count > 0
			&& item.Blocks[0] is MarkdownParagraph paragraph
			&& paragraph.Inlines.Count > 0
			&& paragraph.Inlines[0] is MarkdownTaskCheckbox;
	}

	private static MarkdownTablePlan PlanTable(MarkdownTable table, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		int columnCount = table.ColumnAlignments.Count;
		List<MarkdownTableRowPlan> rows = new(table.Rows.Count);

		foreach (MarkdownTableRow row in table.Rows)
		{
			columnCount = Math.Max(columnCount, row.Cells.Count);
			List<MarkdownTableCellPlan> cells = new(row.Cells.Count);

			foreach (MarkdownTableCell cell in row.Cells)
			{
				// The cell pads itself, so the spacing between its blocks would leave dead space above and below the content.
				cells.Add(
					new MarkdownTableCellPlan(
						Padding: MarkdownThickness.Symmetric(theme.TableCellHorizontalPadding, theme.TableCellVerticalPadding),
						BorderThickness: MarkdownThickness.Uniform(MarkdownLayout.TableCellBorderThickness),
						IsBold: row.IsHeader,
						Alignment: cell.Alignment,
						Blocks: PlanBlocks(blocks: cell.Blocks, theme, options, suppressVerticalSpacing: true)
					)
				);
			}

			rows.Add(new MarkdownTableRowPlan(cells));
		}

		return new MarkdownTablePlan(Margin: MarkdownThickness.Below(theme.BlockSpacing), columnCount, rows);
	}

	private static List<MarkdownInlinePlan> PlanInlines(
		IReadOnlyList<MarkdownInline> inlines,
		MarkdownRenderTheme theme,
		MarkdownRenderOptions options
	)
	{
		List<MarkdownInlinePlan> plans = new(inlines.Count);

		foreach (MarkdownInline inline in inlines)
		{
			MarkdownInlinePlan? plan = PlanInline(inline, theme, options);

			if (plan is not null)
				plans.Add(plan);
		}

		return plans;
	}

	private static MarkdownInlinePlan? PlanInline(MarkdownInline inline, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		return inline switch
		{
			MarkdownText text => new MarkdownTextPlan(text.Text),
			MarkdownCodeSpan codeSpan => PlanCodeSpan(codeSpan, theme, options),

			MarkdownLink link => PlanLink(link, theme, options),
			MarkdownEmphasis emphasis => new MarkdownEmphasisPlan(emphasis.Kind, PlanInlines(emphasis.Inlines, theme, options)),
			MarkdownLineBreak => new MarkdownLineBreakPlan(),
			MarkdownTaskCheckbox checkbox => new MarkdownTaskCheckboxPlan(checkbox.IsChecked, checkbox.IsChecked ? CheckedGlyph : UncheckedGlyph),
			MarkdownFootnoteReference reference => new MarkdownFootnoteReferencePlan(reference.Number, ToSuperscript(reference.Number)),
			MarkdownImage image => PlanImage(image, theme, options),
			MarkdownSpan span => new MarkdownSpanPlan(PlanInlines(span.Inlines, theme, options)),
			_ => null,
		};
	}

	private static MarkdownLinkPlan PlanLink(MarkdownLink link, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		Uri? openableUri = GetOpenableUri(link.Url, options);

		// A link is activatable only when its target can be opened and an opener is set. Only an activatable link is a keyboard stop or shows
		// the hand cursor, so a link that a click cannot open adds no dead stop and does not promise a click.
		bool isActivatable = openableUri is not null;

		return new MarkdownLinkPlan(
			OpenableUri: openableUri,
			IsFocusable: isActivatable && (options.AllowLinkFocus ?? options.AllowContentInteraction),
			Inlines: PlanInlines(link.Inlines, theme, options)
		)
		{
			IsUnderlined = options.UnderlineLinks,
			UsesHandCursor = isActivatable && options.UseHandCursorOverLinks,
		};
	}

	private static Uri? GetOpenableUri(string url, MarkdownRenderOptions options)
	{
		if (options.TryOpenLink is null && options.TryOpenLinkFallback is null)
			return null;

		return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && options.SupportedLinkSchemes.Contains(uri.Scheme) ? uri : null;
	}

	// An image whose alt text is empty would otherwise render as nothing at all; its target is shown as a muted italic placeholder so the
	// image stays visible in the flow.
	private static MarkdownInlinePlan PlanImage(MarkdownImage image, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		if (image.AltInlines.Count == 0)
			return new MarkdownImagePlaceholderPlan(image.Url ?? options.ImagePlaceholderText);

		return new MarkdownSpanPlan(PlanInlines(image.AltInlines, theme, options));
	}

	private static string ToSuperscript(int number)
	{
		var text = new StringBuilder();

		foreach (char digit in number.ToString(CultureInfo.InvariantCulture))
			text.Append(digit is >= '0' and <= '9' ? s_superscriptDigits[digit - '0'] : digit.ToString());

		return text.ToString();
	}

	private static MarkdownInlinePlan PlanCodeSpan(MarkdownCodeSpan codeSpan, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		// A selection covers only the text of its block, so inline code that a user can select is text and not an embedded surface.
		if (options.AllowContentInteraction)
			return new MarkdownCodeTextPlan(codeSpan.Text);

		return new MarkdownCodeSpanPlan(
			Text: codeSpan.Text,
			Padding: MarkdownThickness.Symmetric(theme.InlineCodeHorizontalPadding, theme.InlineCodeVerticalPadding),
			BorderThickness: MarkdownThickness.Uniform(MarkdownLayout.InlineCodeBorderThickness),
			CornerRadius: MarkdownLayout.InlineCodeCornerRadius,

			MaxWidth: MarkdownLayout.GetInnerContentWidth(
				theme.MaxCodeWidth,
				theme.InlineCodeHorizontalPadding,
				MarkdownLayout.InlineCodeBorderThickness
			)
		);
	}
}
