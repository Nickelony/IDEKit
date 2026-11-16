using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Pins the header lines of the scopes that one editor's view is inside to the top of the view, over the symbols
/// that the editor shares.
/// </summary>
internal sealed class SampleStickyScroll : IDisposable
{
	private readonly StickyScrollStrip _strip = new();
	private readonly StickyScrollController _controller;

	/// <param name="editor">The editor whose view the strip covers.</param>
	/// <param name="symbols">Keeps the symbols of the editor's document.</param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleStickyScroll(TextEditor editor, DocumentSymbolController symbols, ILogger? logger = null) =>
		_controller = StickyScrollControllerFactory.Create(textArea: editor.TextArea, symbols, strip: _strip, logger: logger);

	public void Dispose() => _controller.Dispose();
}
