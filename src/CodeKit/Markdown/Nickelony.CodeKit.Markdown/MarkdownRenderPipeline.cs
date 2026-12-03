using Nickelony.CodeKit.Markdown.Model;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Markdown;

/// <summary>
/// Runs the steps the Markdown renderers share around their toolkit-specific emitters: line-terminator normalization,
/// the whitespace test, the guarded render with its failure report, and the plain-text fallback.
/// </summary>
/// <remarks>
/// A renderer supplies the toolkit-specific steps as delegates, so the order of the steps and the failure policy
/// are defined once. A fatal exception (out of memory, or a canceled operation) is not absorbed by the guarded render
/// and propagates to the caller.
/// </remarks>
public static class MarkdownRenderPipeline
{
	/// <summary>
	/// Renders the content into an element, or into the plain-text element when the content is blank or the render fails.
	/// </summary>
	/// <returns>The viewer of the emitted tree, or the plain-text element.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <remarks>
	/// Blank content yields the plain-text element for an empty string without parsing the content.
	/// </remarks>
	public static TContent CreateContent<TTree, TContent>(
		string markdown,
		MarkdownRenderOptions options,
		Func<MarkdownDocumentModel, TTree> emit,
		Func<TTree, TContent> createViewer,
		Func<string, TContent> createPlainText
	)
		where TTree : class
	{
		ArgumentNullException.ThrowIfNull(markdown);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(emit);
		ArgumentNullException.ThrowIfNull(createViewer);
		ArgumentNullException.ThrowIfNull(createPlainText);

		string normalizedContent = LineTerminatorNormalizer.NormalizeToLineFeeds(markdown);

		if (string.IsNullOrWhiteSpace(normalizedContent))
			return createPlainText(string.Empty);

		TTree? tree = RenderOrNull(normalizedContent, options, emit);

		return tree is null ? createPlainText(normalizedContent) : createViewer(tree);
	}

	/// <summary>
	/// Renders the content into the toolkit's content tree, or into its plain-text tree when the render fails.
	/// </summary>
	/// <returns>The emitted tree, the empty tree, or the plain-text tree.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static TTree CreateContentTree<TTree>(
		string markdown,
		MarkdownRenderOptions options,
		Func<MarkdownDocumentModel, TTree> emit,
		Func<TTree> createEmpty,
		Func<string, TTree> createPlainText
	)
		where TTree : class
	{
		ArgumentNullException.ThrowIfNull(markdown);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(emit);
		ArgumentNullException.ThrowIfNull(createEmpty);
		ArgumentNullException.ThrowIfNull(createPlainText);

		string normalizedContent = LineTerminatorNormalizer.NormalizeToLineFeeds(markdown);

		if (string.IsNullOrWhiteSpace(normalizedContent))
			return createEmpty();

		return RenderOrNull(normalizedContent, options, emit) ?? createPlainText(normalizedContent);
	}

	/// <summary>Creates the plain-text element for the content without parsing it as Markdown.</summary>
	/// <typeparam name="TContent">The type of the element the entry point returns.</typeparam>
	/// <param name="text">The text content to show.</param>
	/// <param name="createPlainText">Creates the plain-text element for the given normalized content.</param>
	/// <returns>The plain-text element.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static TContent CreatePlainTextContent<TContent>(string text, Func<string, TContent> createPlainText)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(createPlainText);

		return createPlainText(LineTerminatorNormalizer.NormalizeToLineFeeds(text));
	}

	private static TTree? RenderOrNull<TTree>(string normalizedContent, MarkdownRenderOptions options, Func<MarkdownDocumentModel, TTree> emit)
		where TTree : class
	{
		try
		{
			MarkdownDocumentModel model = MarkdownDocumentModelBuilder.Build(
				normalizedContent,
				options.SupportedLinkSchemes,
				options.ImagePlaceholderText
			);

			return emit(model);
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
		{
			// A non-fatal failure is reported and yields null, which selects the plain-text fallback. The fallback keeps
			// tooltips resilient, but the failure stays observable.
			MarkdownRenderFailureReporter.ReportFailure(exception, options);
			return null;
		}
	}
}
