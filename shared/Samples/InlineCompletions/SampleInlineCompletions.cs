using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineCompletions;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlineCompletions;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Draws the suggestion of one editor as faded text after its caret, over the answers of an inline completion provider.
/// </summary>
internal sealed class SampleInlineCompletions : IDisposable
{
	private readonly InlineCompletionController _controller;
	private readonly InlineCompletionGenerator _generator;

	/// <param name="editor">The editor whose text view draws the suggestion.</param>
	/// <param name="provider">Answers the suggestion requests.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="isPopupOpen">
	/// Tells whether the completion window of the editor is open, so it takes the keys first.
	/// </param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleInlineCompletions(
		TextEditor editor,
		IInlineCompletionProvider provider,
		DocumentUri documentUri,
		Func<bool>? isPopupOpen = null,
		ILogger? logger = null
	)
	{
		InlineCompletionGenerator? generator = null;

		_controller = InlineCompletionControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			provider,
			configureGenerator: created => generator = created,
			handleKeys: true,
			isPopupOpen,
			logger: logger
		);

		_generator = generator ?? throw new InvalidOperationException("The factory did not configure the generator.");
	}

	/// <summary>Whether suggestions are asked for and drawn.</summary>
	internal bool IsEnabled
	{
		get => _controller.IsEnabled;
		set => _controller.IsEnabled = value;
	}

	/// <summary>The suggestion on show, which a test or an agent reads.</summary>
	internal InlineCompletionGhost? Current => _generator.Ghost;

	/// <summary>Asks for a suggestion at the caret now.</summary>
	internal void Trigger() => _controller.Trigger();

	public void Dispose() => _controller.Dispose();
}
