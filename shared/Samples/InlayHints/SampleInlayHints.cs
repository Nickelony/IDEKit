using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlayHints;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlayHints;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Draws the inlay hints of one editor between its characters, over the answers of a hint provider for the lines
/// the editor shows.
/// </summary>
internal sealed class SampleInlayHints : IDisposable
{
	private readonly InlayHintController _controller;
	private readonly InlayHintGenerator _generator;

	/// <param name="editor">The editor whose text view draws the hints.</param>
	/// <param name="provider">
	/// Answers the hint requests, and resolves a hint when it implements <see cref="IInlayHintResolver"/>.
	/// </param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleInlayHints(TextEditor editor, IInlayHintProvider provider, DocumentUri documentUri, ILogger? logger = null)
	{
		InlayHintGenerator? generator = null;

		_controller = InlayHintControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			provider,
			configureGenerator: created => generator = created,
			logger: logger
		);

		_generator = generator ?? throw new InvalidOperationException("The factory did not configure the generator.");
	}

	/// <summary>Whether the hints are asked for and drawn.</summary>
	internal bool IsEnabled
	{
		get => _controller.IsEnabled;
		set => _controller.IsEnabled = value;
	}

	/// <summary>The hints on show with the offset each stands at now, which a test or an agent reads.</summary>
	internal IReadOnlyList<(int Offset, InlayHint Hint)> Current => _generator.Hints;

	public void Dispose() => _controller.Dispose();
}
