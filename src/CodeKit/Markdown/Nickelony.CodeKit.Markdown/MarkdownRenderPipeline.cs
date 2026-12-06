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
	/// <typeparam name="TTree">The type of the toolkit tree that <paramref name="emit"/> writes.</typeparam>
	/// <typeparam name="TContent">The type of the element the entry point returns.</typeparam>
	/// <param name="markdown">The Markdown to render.</param>
	/// <param name="options">The render options, whose logger receives the report of a failed render.</param>
	/// <param name="emit">
	/// Writes the toolkit tree from the content model, and runs on the calling thread. A non-fatal exception selects
	/// the plain-text result and is reported through <see cref="MarkdownRenderOptions.Logger"/>.
	/// </param>
	/// <param name="createViewer">Creates the element that shows the emitted tree.</param>
	/// <param name="createPlainText">
	/// Creates the plain-text element. It receives the line-feed-normalized content when the render failed, and an
	/// empty string when the content is blank.
	/// </param>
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
	/// <typeparam name="TTree">The type of the toolkit tree that <paramref name="emit"/> writes.</typeparam>
	/// <param name="markdown">The Markdown to render.</param>
	/// <param name="options">The render options, whose logger receives the report of a failed render.</param>
	/// <param name="emit">
	/// Writes the toolkit tree from the content model, and runs on the calling thread. A non-fatal exception selects
	/// the plain-text result and is reported through <see cref="MarkdownRenderOptions.Logger"/>.
	/// </param>
	/// <param name="createEmpty">Creates the empty tree, and is called only for blank content.</param>
	/// <param name="createPlainText">Creates the plain-text tree from the line-feed-normalized content.</param>
	/// <returns>The emitted tree, the empty tree, or the plain-text tree.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <remarks>
	/// Blank content yields <paramref name="createEmpty"/> without parsing the content.
	/// </remarks>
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
			MarkdownDocumentModel model = MarkdownDocumentModelBuilder.Build(normalizedContent);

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
