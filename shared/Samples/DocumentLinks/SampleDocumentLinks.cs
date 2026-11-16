using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentLinks;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentLinks;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Underlines the links of one editor, over the ranges a link provider answers, and opens one on a Ctrl+click
/// or a command.
/// </summary>
internal sealed class SampleDocumentLinks : IDisposable
{
	private readonly TextEditor _editor;
	private readonly DocumentLinkController _controller;
	private readonly DocumentLinkColorizer _colorizer;

	/// <param name="editor">
	/// The editor whose text view underlines the links and whose caret names the link a command opens.
	/// </param>
	/// <param name="provider">Answers the link requests, and resolves a link that it lists without a target.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="openAsync">Opens the target of a link and reports whether it did.</param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleDocumentLinks(
		TextEditor editor,
		IDocumentLinkProvider provider,
		DocumentUri documentUri,
		Func<DocumentUri, CancellationToken, Task<bool>> openAsync,
		ILogger? logger = null
	)
	{
		_editor = editor;

		DocumentLinkColorizer? colorizer = null;

		_controller = DocumentLinkControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			provider,
			tryOpenAsync: openAsync,
			configureColorizer: created => colorizer = created,
			logger: logger
		);

		_colorizer = colorizer ?? throw new InvalidOperationException("The factory did not configure the colorizer.");
	}

	/// <summary>The links on show, which a test or an agent reads.</summary>
	internal IReadOnlyList<DocumentLink> Current => _colorizer.Links;

	/// <summary>Opens the target of the link that holds the caret.</summary>
	/// <returns>
	/// <see langword="true"/> when a link holds the caret and the host
	/// opened its target; otherwise, <see langword="false"/>.
	/// </returns>
	internal async Task<bool> OpenAtCaretAsync() =>
		_colorizer.FindAt(_editor.CaretOffset) is { } link && await _controller.OpenAsync(link).ConfigureAwait(true);

	public void Dispose() => _controller.Dispose();
}
