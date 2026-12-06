using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;

#else
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;

#endif // AVALONIA

/// <summary>
/// Creates a <see cref="SemanticTokensController"/> that colors the semantic tokens of one document in a text area.
/// </summary>
/// <remarks>
/// The controller must be created on the thread that owns the text area, because it adds a line transformer
/// to the text view.
/// </remarks>
public static class SemanticTokensControllerFactory
{
	/// <summary>
	/// Colors the tokens that <paramref name="source"/> publishes for <paramref name="documentUri"/>
	/// in <paramref name="textArea"/>.
	/// </summary>
	/// <param name="textArea">The text area whose text view the tokens color.</param>
	/// <param name="documentUri">The document whose tokens the controller shows.</param>
	/// <param name="identityPolicy">
	/// The identity policy of the host, which decides whether the document URI of a source's update
	/// names <paramref name="documentUri"/>.
	/// </param>
	/// <param name="source">The source that pushes the semantic tokens of every document it knows.</param>
	/// <param name="styleResolver">The resolver that maps tokens to visual styles each time a line is drawn.</param>
	/// <param name="hooks">
	/// The changes of the text that map a late set through the typing since and the request for the lines on show,
	/// or <see langword="null"/> for a controller that applies each set to the current text and asks for nothing.
	/// </param>
	/// <param name="options">
	/// The limits of the mapping and the delay of the request for the lines on show,
	/// or <see langword="null"/> for <see cref="SemanticTokensControllerOptions.Default"/>.
	/// </param>
	/// <param name="logger">An optional logger for the failure of a range request.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the colorizer from the text view.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentUri"/>, <paramref name="identityPolicy"/>,
	/// <paramref name="source"/> or <paramref name="styleResolver"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	/// <remarks>
	/// A second editor of an open document colors the tokens that the source already published, because the first
	/// delivery carries them. When the text area replaces its document, the controller clears its tokens
	/// and listens no more, so a host creates a new one.
	/// </remarks>
	public static SemanticTokensController Create(
		TextArea textArea,
		DocumentUri documentUri,
		DocumentIdentityPolicy identityPolicy,
		ISemanticTokensSource source,
		ISemanticTokenStyleResolver styleResolver,
		SemanticTokensControllerHooks? hooks = null,
		SemanticTokensControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(identityPolicy);
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(styleResolver);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		UiDispatcher.From(textArea.Dispatcher).VerifyAccess();

		return new SemanticTokensController(
			textArea,
			documentUri,
			identityPolicy,
			source,
			styleResolver,
			hooks: hooks ?? new SemanticTokensControllerHooks(),
			options: options ?? SemanticTokensControllerOptions.Default,
			logger
		);
	}
}
