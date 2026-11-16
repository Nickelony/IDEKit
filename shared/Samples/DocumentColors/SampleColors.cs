using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentColors;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentColors;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Draws a swatch in front of each color of one editor, and lists the ways to write a color that the user pressed.
/// </summary>
internal sealed class SampleColors : IDisposable
{
	private readonly TextEditor _editor;
	private readonly DocumentColorController _controller;
	private readonly DocumentColorGenerator _generator;

	private DocumentColor? _pressed;

	/// <param name="editor">
	/// The editor whose text view draws the swatches and whose text a presentation changes.
	/// </param>
	/// <param name="provider">
	/// Answers the color requests, and writes a color back when it implements <see cref="IColorPresentationProvider"/>.
	/// </param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="runCommand">
	/// Runs a command of the window by its id, such as the one that lists the presentations of a color.
	/// </param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleColors(
		TextEditor editor,
		IDocumentColorProvider provider,
		DocumentUri documentUri,
		Action<string> runCommand,
		ILogger? logger = null
	)
	{
		_editor = editor;

		DocumentColorGenerator? generator = null;

		_controller = DocumentColorControllerFactory.Create(
			editor,
			documentUri,
			provider,

			configureGenerator: created =>
			{
				generator = created;

				// A click on a swatch lists the presentations of its color in the command that a menu item and a key run as well.
				created.ColorActivated += (sender, e) => HandleColorActivated(sender, e, runCommand);
			},

			logger: logger
		);

		_generator = generator ?? throw new InvalidOperationException("The factory did not configure the generator.");
	}

	/// <summary>Whether the colors are asked for and drawn.</summary>
	internal bool IsEnabled
	{
		get => _controller.IsEnabled;
		set => _controller.IsEnabled = value;
	}

	/// <summary>The colors on show, which a test or an agent reads.</summary>
	internal IReadOnlyList<DocumentColor> Current => _generator.Colors;

	/// <summary>
	/// Takes the color whose swatch the user pressed last, or finds the color that holds the caret when no swatch
	/// was pressed.
	/// </summary>
	/// <returns>
	/// The color, or <see langword="null"/> when no swatch was pressed and the caret is outside every color.
	/// </returns>
	internal DocumentColor? TakePressedOrAtCaret()
	{
		DocumentColor? pressed = _pressed;
		_pressed = null;

		if (pressed is not null)
			return pressed;

		int caret = _editor.CaretOffset;

		foreach (DocumentColor color in Current)
		{
			if (color.Range.Offset <= caret && caret <= color.Range.EndOffset)
				return color;
		}

		return null;
	}

	/// <summary>Lists the ways to write a color of <see cref="Current"/>.</summary>
	/// <param name="color">A color of <see cref="Current"/>.</param>
	internal Task<IReadOnlyList<ColorPresentation>> GetPresentationsAsync(DocumentColor color) => _controller.GetPresentationsAsync(color);

	/// <summary>Writes a presentation that the latest <see cref="GetPresentationsAsync"/> call returned.</summary>
	/// <param name="presentation">The presentation to write.</param>
	/// <returns><see langword="true"/> when the document took the edits; otherwise, <see langword="false"/>.</returns>
	internal bool TryApply(ColorPresentation presentation) => _controller.TryApplyPresentation(presentation);

	public void Dispose() => _controller.Dispose();

	private void HandleColorActivated(object? sender, ColorActivatedEventArgs e, Action<string> runCommand)
	{
		_pressed = e.Color;
		runCommand(SampleCommandIds.ChangeColor);
	}
}
