namespace Nickelony.CodeKit.Markdown.Planning;

/// <summary>Emits a block plan, or the plain text of the block's source when emitting the block fails.</summary>
/// <remarks>
/// An emitter passes every block it emits through <see cref="Emit"/>, nested blocks included, so a failing block
/// costs only itself: the blocks around it and the block that holds it stay rendered. A block with no <see cref="MarkdownBlockPlan.SourceText"/>
/// has nothing to show, so its failure propagates to the block that holds it and, from the outermost block, to the whole-document
/// fallback of <see cref="MarkdownRenderPipeline.CreateContent{TTree, TContent}"/>. A fatal exception (out of memory, or a canceled operation)
/// is not absorbed.
/// </remarks>
public static class MarkdownBlockFallback
{
	/// <summary>Emits a block plan, or a plain-text paragraph of the block's source when emitting the block fails.</summary>
	/// <typeparam name="TElement">The type of the element the emitter produces for a block.</typeparam>
	/// <param name="plan">The plan of the block to emit.</param>
	/// <param name="theme">The theme that supplies the spacing of the fallback paragraph.</param>
	/// <param name="options">The rendering options that carry the logger.</param>
	/// <param name="emit">Emits one block plan into a toolkit element, including the elements of the blocks it holds.</param>
	/// <returns>The emitted element, or the element of a paragraph that shows <see cref="MarkdownBlockPlan.SourceText"/> line by line.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <remarks>
	/// The failure is reported once through <see cref="MarkdownRenderOptions.Logger"/>, with the kind of the block and the exception.
	/// The fallback paragraph keeps the vertical spacing the failed plan suppressed. An exception thrown while the fallback is emitted propagates.
	/// </remarks>
	public static TElement Emit<TElement>(
		MarkdownBlockPlan plan,
		MarkdownRenderTheme theme,
		MarkdownRenderOptions options,
		Func<MarkdownBlockPlan, TElement> emit
	)
	{
		ArgumentNullException.ThrowIfNull(plan);
		ArgumentNullException.ThrowIfNull(theme);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(emit);

		string? sourceText = plan.SourceText;

		try
		{
			return emit(plan);
		}
		catch (Exception exception) when (sourceText is not null && exception is not (OutOfMemoryException or OperationCanceledException))
		{
			MarkdownRenderFailureReporter.ReportBlockFailure(exception, GetBlockKind(plan), options);
		}

		return emit(CreateFallbackPlan(plan, sourceText, theme));
	}

	private static string GetBlockKind(MarkdownBlockPlan plan)
	{
		string name = plan.GetType().Name;
		return name.EndsWith("Plan", StringComparison.Ordinal) ? name[..^"Plan".Length] : name;
	}

	private static MarkdownParagraphPlan CreateFallbackPlan(MarkdownBlockPlan failed, string sourceText, MarkdownRenderTheme theme)
	{
		List<MarkdownInlinePlan> inlines = [];

		// The source keeps its line feeds as hard breaks, because a flow document folds a line feed inside a run into a space.
		foreach (string line in sourceText.Split('\n'))
		{
			if (inlines.Count > 0)
				inlines.Add(new MarkdownLineBreakPlan());

			if (line.Length > 0)
				inlines.Add(new MarkdownTextPlan(line));
		}

		return new MarkdownParagraphPlan(Margin: MarkdownThickness.Below(theme.BlockSpacing), inlines)
		{
			SuppressVerticalSpacing = failed.SuppressVerticalSpacing,
		};
	}
}
