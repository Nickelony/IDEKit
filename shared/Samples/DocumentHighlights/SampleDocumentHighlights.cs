using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Marks the occurrences of the symbol at the caret of one editor, over the ranges a highlight provider answers
/// once the caret rests.
/// </summary>
internal sealed class SampleDocumentHighlights : IDisposable
{
	private readonly DocumentHighlightController _controller;
	private readonly DocumentHighlightRenderer _renderer;

	/// <param name="editor">The editor whose caret names the symbol and whose text view draws the occurrences.</param>
	/// <param name="provider">Answers the highlight requests.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleDocumentHighlights(TextEditor editor, IDocumentHighlightProvider provider, DocumentUri documentUri, ILogger? logger = null)
	{
		DocumentHighlightRenderer? renderer = null;

		_controller = DocumentHighlightControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			provider,
			configureRenderer: created => renderer = created,
			logger: logger
		);

		_renderer = renderer ?? throw new InvalidOperationException("The factory did not configure the renderer.");
	}

	/// <summary>The occurrences on show, which a test or an agent reads.</summary>
	internal IReadOnlyList<DocumentHighlight> Current => _renderer.Highlights;

	public void Dispose() => _controller.Dispose();
}
