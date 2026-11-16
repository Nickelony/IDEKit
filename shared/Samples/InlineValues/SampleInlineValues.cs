using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineValues;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlineValues;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Draws the inline values of one editor at the end of its lines, as if a debugger were stopped on the line
/// of the caret.
/// </summary>
/// <remarks>
/// The sample has no debugger, so the caret stands in for the stopped location:
/// the values appear on the lines up to the caret line and follow the caret as it moves. A variable lookup is answered
/// from the script itself, as <see cref="LocalValueProvider.Evaluate"/> says.
/// </remarks>
internal sealed class SampleInlineValues : IDisposable
{
	private const int FrameId = 1;

	private readonly TextEditor _editor;
	private readonly InlineValueController _controller;
	private readonly InlineValueGenerator _generator;

	private bool _isEnabled;

	/// <param name="editor">
	/// The editor whose caret marks the stopped location and whose text view draws the values.
	/// </param>
	/// <param name="provider">Answers the value requests.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleInlineValues(TextEditor editor, IInlineValueProvider provider, DocumentUri documentUri, ILogger? logger = null)
	{
		_editor = editor;

		InlineValueGenerator? generator = null;

		_controller = InlineValueControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			provider,
			evaluateAsync: Evaluate,
			configureGenerator: created => generator = created,
			logger: logger
		);

		_generator = generator ?? throw new InvalidOperationException("The factory did not configure the generator.");

		editor.TextArea.Caret.PositionChanged += HandleCaretMoved;
	}

	/// <summary>Whether the values are asked for and drawn.</summary>
	internal bool IsEnabled
	{
		get => _isEnabled;
		set
		{
			_isEnabled = value;
			UpdateContext();
		}
	}

	/// <summary>The values on show with the range each describes now, which a test or an agent reads.</summary>
	internal IReadOnlyList<(TextRange Range, string Text)> Current => _generator.Values;

	public void Dispose()
	{
		_editor.TextArea.Caret.PositionChanged -= HandleCaretMoved;
		_controller.Dispose();
	}

	private Task<string?> Evaluate(InlineValue value, CancellationToken cancellationToken) =>
		Task.FromResult(LocalValueProvider.Evaluate(_editor.Document.Text, value.Text));

	private void HandleCaretMoved(object? sender, EventArgs e) => UpdateContext();

	// The stopped location is the empty range at the start of the caret line, so typing within the line keeps the context and asks nothing new.
	private void UpdateContext()
	{
		if (!_isEnabled || _editor.Document is not { } document)
		{
			_controller.Context = null;
			return;
		}

		int lineStart = document.GetLineByNumber(_editor.TextArea.Caret.Line).Offset;

		_controller.Context = new InlineValueContext(FrameId, new TextRange(lineStart, 0));
	}
}
